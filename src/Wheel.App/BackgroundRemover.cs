using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using Wheel.Core;
using Wheel.Core.Packs;

namespace Wheel.App;

/// <summary>
/// "Remove BG": the subject on a transparent background, saved as "name (no background).png" beside the picture.
/// On a Mac with macOS 14 or later, Apple's own subject lifting (Vision, built in). Elsewhere, the IS-Net model
/// (a one-time 46 MB download, <see cref="KnownPacks.BackgroundRemover"/>) run offline with ONNX Runtime.
/// </summary>
internal static class BackgroundRemover
{
    private const int Side = 1024; // IS-Net looks at the picture at 1024 × 1024
    private static readonly object Sync = new();
    private static InferenceSession? _session;
    private static Timer? _release;

    public static PackInfo Pack => KnownPacks.BackgroundRemover;

    /// <summary>Apple Vision does it, nothing to download.</summary>
    public static bool BuiltIn => OcrEngine.CanRemoveBackground;

    /// <summary>Remove BG can be offered on this computer (now, or after the download).</summary>
    public static bool CanOffer => BuiltIn || Pack.ForThisComputer is not null;

    /// <summary>Ready to run without downloading anything.</summary>
    public static bool IsReady => BuiltIn || HasModel(MediaEngine.Packs);

    private static bool HasModel(PackManager packs) =>
        packs.IsInstalled(Pack) && File.Exists(Path.Combine(packs.FolderFor(Pack), KnownPacks.BackgroundModel));

    public static string OutputFor(string input) => OutputPaths.Beside(input, ".png", "no background");

    public static async Task<JobResult> RunAsync(string input, CancellationToken ct = default)
    {
        if (BuiltIn)
            return await OcrEngine.RemoveBackgroundAsync(input, ct);
        if (!HasModel(MediaEngine.Packs))
            return JobResult.Fail(Tr("The background remover isn't downloaded yet."));
        return await RunWithModelAsync(Path.Combine(MediaEngine.Packs.FolderFor(Pack), KnownPacks.BackgroundModel), input, OutputFor(input), ct);
    }

    /// <summary>Cuts out <paramref name="input"/> with the model at <paramref name="model"/> (also used by the self-test).</summary>
    public static async Task<JobResult> RunWithModelAsync(string model, string input, string output, CancellationToken ct = default)
    {
        SKBitmap picture;
        try { picture = await ImageEngine.LoadForEditingAsync(input); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            return JobResult.Fail(Trf($"{Path.GetFileName(input)}: couldn't read the picture ({ex.Message})."));
        }
        using (picture)
        {
            try
            {
                var result = await Task.Run(() =>
                {
                    var mask = Mask(model, picture, ct);
                    using var cut = Apply(picture, mask);
                    ImageEngine.SaveEdited(cut, output);
                    return output;
                }, ct);
                return JobResult.Ok(result);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException
                                           or TypeInitializationException or BadImageFormatException)
            {
                Log.Write(ex);
                return JobResult.Fail(Trf($"The background remover couldn't start on this computer: {ex.Message}"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return JobResult.Fail($"{Path.GetFileName(input)}: {ex.Message}");
            }
        }
    }

    /// <summary>How much of each pixel is the subject (0-255), at the picture's own size.</summary>
    private static byte[] Mask(string model, SKBitmap picture, CancellationToken ct)
    {
        // The picture at 1024 × 1024, as the model wants it: RGB planes, each value (v / 255) - 0.5.
        var info = new SKImageInfo(Side, Side, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var small = picture.Resize(info, SKFilterQuality.Medium) ?? throw new IOException(Tr("Couldn't scale the picture."));
        var rgba = Read(small, info);
        var input = new float[3 * Side * Side];
        for (int i = 0, plane = Side * Side; i < plane; i++)
        {
            input[i] = rgba[i * 4] / 255f - 0.5f;
            input[plane + i] = rgba[i * 4 + 1] / 255f - 0.5f;
            input[2 * plane + i] = rgba[i * 4 + 2] / 255f - 0.5f;
        }
        ct.ThrowIfCancellationRequested();

        float[] raw;
        lock (Sync)
        {
            var session = Session(model);
            using var outputs = session.Run([NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(),
                new DenseTensor<float>(input, [1, 3, Side, Side]))]);
            raw = outputs.First().AsTensor<float>().ToArray(); // [1, 1, 1024, 1024]
            KeepForAWhile();
        }

        // Stretched to 0-1, then the faint haze at both ends cleared, so edges are crisp and the background really empty.
        float lo = raw.Min(), hi = raw.Max(), span = Math.Max(hi - lo, 1e-6f);
        var mask = new byte[Side * Side];
        for (var i = 0; i < mask.Length; i++)
        {
            var v = ((raw[i] - lo) / span - 0.03f) / 0.94f;
            mask[i] = (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
        }

        // Back to the picture's size, smoothly.
        using var grey = new SKBitmap(new SKImageInfo(Side, Side, SKColorType.Gray8, SKAlphaType.Opaque));
        Marshal.Copy(mask, 0, grey.GetPixels(), mask.Length);
        var full = new SKImageInfo(picture.Width, picture.Height, SKColorType.Gray8, SKAlphaType.Opaque);
        using var scaled = grey.Resize(full, SKFilterQuality.High) ?? throw new IOException(Tr("Couldn't scale the mask."));
        return Read(scaled, full);
    }

    /// <summary>The picture with the mask as its transparency (keeping any transparency it already had).</summary>
    private static SKBitmap Apply(SKBitmap picture, byte[] mask)
    {
        var info = new SKImageInfo(picture.Width, picture.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = Read(picture, info);
        for (var i = 0; i < mask.Length; i++)
            pixels[i * 4 + 3] = (byte)(pixels[i * 4 + 3] * mask[i] / 255);
        var cut = new SKBitmap(info);
        Marshal.Copy(pixels, 0, cut.GetPixels(), pixels.Length);
        return cut;
    }

    /// <summary>The bitmap's pixels in the given layout, tightly packed.</summary>
    private static byte[] Read(SKBitmap bitmap, SKImageInfo info)
    {
        var bytes = new byte[info.BytesSize];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            using var source = bitmap.PeekPixels() ?? throw new IOException(Tr("Couldn't read the picture's pixels."));
            if (!source.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
                throw new IOException(Tr("Couldn't read the picture's pixels."));
        }
        finally { handle.Free(); }
        return bytes;
    }

    private static InferenceSession Session(string model)
    {
        if (_session is not null) return _session;
        using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        return _session = new InferenceSession(model, options);
    }

    /// <summary>Unloads the model now (before its files are removed).</summary>
    public static void Release()
    {
        lock (Sync)
        {
            _session?.Dispose();
            _session = null;
        }
    }

    /// <summary>The model stays loaded for 2 minutes after the last picture (quick for a batch), then frees its memory.</summary>
    private static void KeepForAWhile()
    {
        _release ??= new Timer(_ => Release());
        _release.Change(TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
    }
}
