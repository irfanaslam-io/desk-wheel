using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;
using Wheel.Core;
using Wheel.Core.Editing;
using Wheel.Core.Files;

namespace Wheel.App;

internal sealed partial class EditorWindow
{
    private readonly string _sessionId = Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource _lifetime = new();
    private string? _sourceData;
    private bool _autosaving;
    private int _recoveryEpoch;
    private int _documentGeneration;
    private bool IsCurrentDocument(int generation) => !_closed && generation == _documentGeneration;
    private bool CompleteSave(EditState state, int generation, string? projectPath = null)
    {
        if (!IsCurrentDocument(generation))
            return false;
        if (projectPath is not null)
            _projectPath = projectPath;
        _saved = state;
        if (!Dirty)
            ClearRecovery();
        LayoutImage();
        return true;
    }

    private void ClearRecovery()
    {
        _recoveryEpoch++;
        SafeFile.Delete(RecoveryPath);
    }

    private static readonly FilePickerFileType ImageTypes = new("Images")
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif", "*.tif", "*.tiff", "*.heic"]
    };
    private static readonly FilePickerFileType ProjectTypes = new("Desk Wheel project")
    {
        Patterns = ["*.dwedit"]
    };
    private EditorProject Document(EditState? state = null)
    {
        if (_sourceData is null)
        {
            using var data = _source.Encode(SKEncodedImageFormat.Png, 100);
            _sourceData = Convert.ToBase64String(data.ToArray());
        }

        return new(1, System.IO.Path.GetFileName(_sourcePath), _sourceData, state ?? History.Current);
    }

    private async Task<string?> PickSave(string extension, string title)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new() { Title = Tr(title), DefaultExtension = extension, SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(_sourcePath) + " (edited)." + extension, ShowOverwritePrompt = true, FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = ["*." + extension] }] });
        var path = file?.TryGetLocalPath();
        if (path is not null && !System.IO.Path.GetExtension(path).Equals("." + extension, StringComparison.OrdinalIgnoreCase))
            path += "." + extension;
        return path;
    }

    private async Task<string?> PickOpen(FilePickerFileType type)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = Tr("Open"), AllowMultiple = false, FileTypeFilter = [type] });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> Choose(string title, string message, params string[] choices)
    {
        var dialog = new Window
        {
            Title = Tr(title),
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16
        };
        content.Children.Add(new TextBlock { Text = Tr(message), TextWrapping = TextWrapping.Wrap });
        var buttons = new WrapPanel
        {
            ItemSpacing = 8,
            LineSpacing = 6
        };
        foreach (var choice in choices)
        {
            var b = Button(choice, () => dialog.Close(choice));
            if (choice == "Cancel")
                b.IsCancel = true;
            buttons.Children.Add(b);
        }

        content.Children.Add(buttons);
        dialog.Content = content;
        return await dialog.ShowDialog<string?>(this);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        FlushPending();
        CommitTyping();
        if (_allowClose || !Dirty)
        {
            _propertyTimer.Stop();
            _lifetime.Cancel();
            if (!Dirty)
                ClearRecovery();
            return;
        }

        e.Cancel = true;
        if (_askingClose)
            return;
        _askingClose = true;
        try
        {
            var choice = await Choose("Unsaved changes", "Save your changes before closing?", "Save", "Discard", "Cancel");
            if (choice == "Discard" || choice == "Save" && await Export() && !Dirty)
            {
                _allowClose = true;
                ClearRecovery();
                Close();
            }
        }
        finally
        {
            _askingClose = false;
        }
    }

    private async Task Finish()
    {
        if (await Export() && !Dirty)
        {
            _allowClose = true;
            ClearRecovery();
            Close();
        }
    }

    private async Task<bool> SaveProject()
    {
        FlushPending();
        CommitTyping();
        if (_busy || _closed)
            return false;
        var generation = _documentGeneration;
        try
        {
            var path = _projectPath ?? await PickSave("dwedit", "Save project");
            if (path is null || !IsCurrentDocument(generation))
                return false;
            var doc = Document();
            _busy = true;
            await Task.Run(() => EditorDocuments.Save(path, doc));
            if (!CompleteSave(doc.State, generation, path))
                return false;
            _notify(Tr("Saved"), System.IO.Path.GetFileName(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Error(ex);
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task<bool> MayReplace()
    {
        FlushPending();
        CommitTyping();
        if (_busy || _closed)
            return false;
        var generation = _documentGeneration;
        if (!Dirty)
            return true;
        var choice = await Choose("Unsaved changes", "Save your changes before opening another project?", "Save project", "Discard", "Cancel");
        return IsCurrentDocument(generation) && (choice == "Discard" || choice == "Save project" && await SaveProject() && !Dirty);
    }

    private async Task OpenProject()
    {
        var generation = _documentGeneration;
        try
        {
            if (!await MayReplace())
                return;
            var path = await PickOpen(ProjectTypes);
            if (path is not null && IsCurrentDocument(generation))
                LoadDocument(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException)
        {
            Error(ex);
        }
    }

    private void LoadDocument(string path)
    {
        if (_closed)
            return;
        var doc = EditorDocuments.Load(path);
        EditorRenderer.ValidateAssets(doc.State);
        var source = EditorRenderer.DecodeEmbedded(doc.SourceImage);
        try
        {
            _ = new EditorMap(source.Width, source.Height, doc.State);
        }
        catch
        {
            source.Dispose();
            throw;
        }

        _documentGeneration++;
        CancelTyping();
        CancelGesture();
        ClearRecovery();
        _source.Dispose();
        _source = source;
        _sourceData = doc.SourceImage;
        _sourcePath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, System.IO.Path.GetFileName(doc.SourceName));
        _projectPath = path;
        History.Reset(doc.State);
        _saved = doc.State;
        _selected.Clear();
        _fit = true;
        _pan = default;
        RefreshInspector();
        Redraw();
    }

    private void RefreshInspector()
    {
        _refreshing = true;
        _bindings.Clear();
        ((TabItem)_inspector.Items[1]!).Content = new ScrollViewer
        {
            Content = ImageProperties()
        };
        ((TabItem)_inspector.Items[2]!).Content = new ScrollViewer
        {
            Content = FrameProperties()
        };
        _refreshing = false;
        RebuildProperties();
    }

    private async Task Autosave()
    {
        if (_closed || !_recoveryDirty || !Dirty || _busy || _autosaving)
            return;
        _autosaving = true;
        var epoch = _recoveryEpoch;
        try
        {
            var doc = Document();
            await Task.Run(() => EditorDocuments.Save(RecoveryPath, doc));
            if (epoch != _recoveryEpoch)
                SafeFile.Delete(RecoveryPath);
            else if (ReferenceEquals(doc.State, History.Current))
                _recoveryDirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write(ex);
        }
        finally
        {
            _autosaving = false;
        }
    }

    private async Task Recover()
    {
        try
        {
            var folder = System.IO.Path.GetDirectoryName(RecoveryPath)!;
            if (!Directory.Exists(folder))
                return;
            var path = Directory.EnumerateFiles(folder, "recovery*.dwedit").Where(p => !string.Equals(p, RecoveryPath, StringComparison.Ordinal)).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (path is null || !await MayReplace())
                return;
            LoadDocument(path);
            _projectPath = null;
            _saved = EditState.Empty;
            _recoveryDirty = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or ArgumentException)
        {
            Error(ex);
        }
    }

    internal static byte[] EncodeExport(SKBitmap image, string format, int quality, int width, int height)
    {
        if (width < 1 || height < 1 || width > 30000 || height > 30000 || (long)width * height > 100_000_000)
            throw new ArgumentException("Invalid export size.");
        using var output = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(output))
        {
            canvas.Clear(format == "JPEG" ? SKColors.White : SKColors.Transparent);
            using var paint = new SKPaint
            {
                FilterQuality = SKFilterQuality.High
            };
            canvas.DrawBitmap(image, new SKRect(0, 0, width, height), paint);
        }

        using var data = output.Encode(format == "JPEG" ? SKEncodedImageFormat.Jpeg : format == "WebP" ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Png, Math.Clamp(quality, 1, 100));
        return data?.ToArray() ?? throw new IOException("The image could not be encoded.");
    }

    private static async Task WriteNew(string path, byte[] bytes)
    {
        var created = false;
        try
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            }
        }
        catch
        {
            if (created)
                SafeFile.Delete(path);
            throw;
        }
    }

    private async Task<bool> Export()
    {
        FlushPending();
        CommitTyping();
        if (_busy || _closed)
            return false;
        var generation = _documentGeneration;
        try
        {
            var snapshot = History.Current;
            using var rendered = EditorRenderer.Render(_source, snapshot);
            var dialog = new Window
            {
                Title = Tr("Export image"),
                Width = 480,
                Height = 620,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var p = new StackPanel
            {
                Spacing = 10,
                Margin = new Thickness(20)
            };
            using var preview = ToAvalonia(rendered);
            p.Children.Add(new Image { Source = preview, Height = 180, Stretch = Stretch.Uniform });
            string format = "PNG";
            int quality = 90;
            var estimate = new TextBlock();
            byte[]? bytes = null;
            var w = Number(p, "Width", rendered.Width, 1, 30000);
            var h = Number(p, "Height", rendered.Height, 1, 30000);
            bool aspect = true, setting = false;
            void Estimate()
            {
                try
                {
                    bytes = EncodeExport(rendered, format, quality, (int)w.Value!, (int)h.Value!);
                    estimate.Text = $"{bytes.Length / 1024d:0.#} KB";
                }
                catch (Exception ex) when (ex is ArgumentException or IOException)
                {
                    bytes = null;
                    estimate.Text = ex.Message;
                }
            }

            w.ValueChanged += (_, _) =>
            {
                if (aspect && !setting)
                {
                    setting = true;
                    h.Value = w.Value * rendered.Height / rendered.Width;
                    setting = false;
                }

                Estimate();
            };
            h.ValueChanged += (_, _) =>
            {
                if (aspect && !setting)
                {
                    setting = true;
                    w.Value = h.Value * rendered.Width / rendered.Height;
                    setting = false;
                }

                Estimate();
            };
            p.Children.Add(Check("Lock aspect ratio", true, v => aspect = v));
            Choice(p, "Format", ["PNG", "JPEG", "WebP"], 0, i =>
            {
                format = new[]
                {
                    "PNG",
                    "JPEG",
                    "WebP"
                }[i];
                Estimate();
            });
            Number(p, "Quality", quality, 1, 100, v =>
            {
                quality = (int)v;
                Estimate();
            });
            p.Children.Add(new TextBlock { Text = Tr("JPEG uses a white background for transparent pixels."), TextWrapping = TextWrapping.Wrap });
            p.Children.Add(estimate);
            p.Children.Add(Button("Save", () =>
            {
                Estimate();
                if (bytes is not null)
                    dialog.Close(true);
            }));
            p.Children.Add(Button("Cancel", () => dialog.Close(false)));
            dialog.Content = new ScrollViewer
            {
                Content = p
            };
            Estimate();
            if (!await dialog.ShowDialog<bool>(this) || bytes is null || !IsCurrentDocument(generation))
                return false;
            var path = await PickSave(format == "JPEG" ? "jpg" : format == "WebP" ? "webp" : "png", "Export image");
            if (path is null || !IsCurrentDocument(generation))
                return false;
            path = OutputPaths.Unique(path);
            _busy = true;
            await WriteNew(path, bytes);
            if (!CompleteSave(snapshot, generation))
                return false;
            _notify(Tr("Saved"), System.IO.Path.GetFileName(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            Error(ex);
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task Copy()
    {
        FlushPending();
        CommitTyping();
        var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wheel-editor-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using var image = EditorRenderer.Render(_source, History.Current);
            await File.WriteAllBytesAsync(temp, EncodeExport(image, "PNG", 100, image.Width, image.Height));
            await _platform.CopyImageAsync(temp);
            _notify(Tr("Copied"), Tr("The edited image is on the clipboard"));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            Error(ex);
        }
        finally
        {
            SafeFile.Delete(temp);
        }
    }

    private async Task PickOverlay()
    {
        var generation = _documentGeneration;
        var path = await PickOpen(ImageTypes);
        if (path is not null && IsCurrentDocument(generation))
            await InsertImage(path);
    }

    private async Task InsertImage(string path)
    {
        var generation = _documentGeneration;
        try
        {
            using var image = await ImageEngine.LoadForEditingAsync(path);
            if (!IsCurrentDocument(generation))
                return;
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            AddOverlay(Convert.ToBase64String(data.ToArray()), image.Width, image.Height);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            Error(ex);
        }
    }

    private void AddOverlay(string data, int width, int height)
    {
        var scale = Math.Min(1, Math.Min(_source.Width * 0.7 / width, _source.Height * 0.7 / height));
        var w = width * scale;
        var h = height * scale;
        var x = (_source.Width - w) / 2;
        var y = (_source.Height - h) / 2;
        var mark = new Annotation(EditTool.Image, x, y, x + w, y + h, 0xFFFFFFFF)
        {
            ImageData = data
        };
        _selected.Clear();
        _selected.Add(mark.Id);
        Apply(History.Current.With(mark));
        SelectTool(EditTool.Select);
    }

    private async Task PasteImage()
    {
        try
        {
            var content = _platform.ReadClipboard();
            if (content?.Png is { } png)
            {
                using var image = EditorRenderer.DecodeEmbedded(Convert.ToBase64String(png));
                AddOverlay(Convert.ToBase64String(png), image.Width, image.Height);
            }
            else if (content?.Files is { Length: > 0 } files)
                await InsertImage(files[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or FormatException)
        {
            Error(ex);
        }
    }

    private async Task AddWatermark()
    {
        var generation = _documentGeneration;
        var text = await PromptWindow.AskAsync(Tr("Watermark"), Tr("Text"), "Desk Wheel");
        if (string.IsNullOrWhiteSpace(text) || !IsCurrentDocument(generation))
            return;
        var mark = Style(new(EditTool.Text, _source.Width * 0.55, _source.Height * 0.85, _source.Width * 0.55, _source.Height * 0.85, _style.ColorArgb, text)) with
        {
            Opacity = 0.55,
            FontSize = Math.Max(12, _source.Width / 35d)
        };
        Apply(History.Current.With(mark));
        SelectTool(EditTool.Select);
        _selected.Add(mark.Id);
        RebuildProperties();
        DrawOverlay();
    }

    private async Task RemoveBackground()
    {
        if (_busy)
            return;
        var generation = _documentGeneration;
        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wheel-cutout-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (!BackgroundRemover.CanOffer)
            {
                _notify(Tr("Remove background"), Tr("Not supported here."));
                return;
            }

            if (!BackgroundRemover.IsReady && !await PackDownloadWindow.EnsureAsync(BackgroundRemover.Pack, Tr("Remove background"), Tr("The background remover isn't downloaded yet."), IconKind.Sparkle))
                return;
            if (!IsCurrentDocument(generation))
                return;
            _busy = true;
            Directory.CreateDirectory(folder);
            var input = System.IO.Path.Combine(folder, "input.png");
            using (var source = History.Current.BaseImage is null ? _source.Copy() : EditorRenderer.DecodeEmbedded(History.Current.BaseImage))
                ImageEngine.SaveEdited(source, input);
            var result = await BackgroundRemover.RunAsync(input, _lifetime.Token);
            if (!result.Success)
            {
                _notify(Tr("Couldn't edit"), result.Error ?? "");
                return;
            }

            var data = Convert.ToBase64String(await File.ReadAllBytesAsync(result.Outputs[0]));
            if (!IsCurrentDocument(generation))
                return;
            Apply(History.Current with { BaseImage = data });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException)
        {
            Error(ex);
        }
        finally
        {
            _busy = false;
            SafeFile.DeleteFolder(folder);
        }
    }

    private EditorPreset Preset() => new(_source.Width, _source.Height, History.Current with { BaseImage = null });
    private async Task SavePreset()
    {
        FlushPending();
        CommitTyping();
        var generation = _documentGeneration;
        var preset = Preset();
        try
        {
            var path = await PickSave("dwpreset", "Save preset");
            if (path is not null && IsCurrentDocument(generation))
                SafeFile.WriteAllText(path, EditorDocuments.PresetJson(preset));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error(ex);
        }
    }

    private static EditState ScalePreset(EditorPreset p, int width, int height)
    {
        EditorDocuments.ValidatePreset(p);
        var sx = (double)width / p.Width;
        var sy = (double)height / p.Height;
        return p.State with
        {
            BaseImage = null,
            Annotations = p.State.Annotations.Select(a => EditObjects.Transform(a, sx, sy, 0, 0) with { Id = Guid.NewGuid().ToString("N") }).ToArray(),
            Crop = p.State.Crop is { } c ? new(c.X * sx, c.Y * sy, c.Width * sx, c.Height * sy) : null
        };
    }

    private async Task LoadPreset()
    {
        var generation = _documentGeneration;
        try
        {
            var path = await PickOpen(new("Desk Wheel preset") { Patterns = ["*.dwpreset"] });
            if (path is null || !IsCurrentDocument(generation))
                return;
            if (new FileInfo(path).Length > EditorDocuments.MaxBytes)
                throw new InvalidDataException("Preset too large.");
            var state = ScalePreset(EditorDocuments.ReadPreset(File.ReadAllText(path)), _source.Width, _source.Height);
            EditorDocuments.Validate(Document(state));
            EditorRenderer.ValidateAssets(state);
            Apply(state);
            RefreshInspector();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException)
        {
            Error(ex);
        }
    }

    private async Task BatchPreset()
    {
        if (_busy)
            return;
        FlushPending();
        CommitTyping();
        var generation = _documentGeneration;
        var preset = Preset();
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = Tr("Batch preset"), AllowMultiple = true, FileTypeFilter = [ImageTypes] });
        if (files.Count == 0 || !IsCurrentDocument(generation))
            return;
        var done = 0;
        var failed = new List<string>();
        _busy = true;
        try
        {
            foreach (var file in files)
            {
                if (_lifetime.IsCancellationRequested)
                    break;
                var path = file.TryGetLocalPath();
                if (path is null)
                    continue;
                try
                {
                    using var source = await ImageEngine.LoadForEditingAsync(path);
                    var state = ScalePreset(preset, source.Width, source.Height);
                    using var image = await Task.Run(() => EditorRenderer.Render(source, state));
                    var output = OutputPaths.Beside(path, ".png", "preset");
                    await WriteNew(output, EncodeExport(image, "PNG", 100, image.Width, image.Height));
                    done++;
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
                {
                    failed.Add(System.IO.Path.GetFileName(path) + ": " + ex.Message);
                }
            }

            _notify(Tr("Batch preset"), $"{done} / {files.Count}\n" + string.Join("\n", failed.Take(3)));
        }
        finally
        {
            _busy = false;
        }
    }

    internal static WriteableBitmap ToAvalonia(SKBitmap bitmap)
    {
        // The screen copy below is BGRA; anything else (decoded pictures are RGBA) is converted first,
        // or red and blue swap places.
        if (bitmap.ColorType != SKColorType.Bgra8888 || bitmap.AlphaType == SKAlphaType.Unpremul)
        {
            using var bgra = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (!bitmap.CopyTo(bgra, SKColorType.Bgra8888))
                using (var canvas = new SKCanvas(bgra))
                    canvas.DrawBitmap(bitmap, 0, 0);
            return ToAvalonia(bgra);
        }

        var wb = new WriteableBitmap(new PixelSize(bitmap.Width, bitmap.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = wb.Lock();
        var rowBytes = bitmap.Width * 4;
        var buffer = new byte[rowBytes];
        for (var y = 0; y < bitmap.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(bitmap.GetPixels() + y * bitmap.RowBytes, buffer, 0, rowBytes);
            System.Runtime.InteropServices.Marshal.Copy(buffer, 0, fb.Address + y * fb.RowBytes, rowBytes);
        }

        return wb;
    }
}
