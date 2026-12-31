using System;
using SkiaSharp;
using Wheel.Core.Editing;

namespace Wheel.App;
/// <summary>
/// Draws an <see cref = "EditState"/> onto a copy of the image with Skia. Used both for the editor's live view and
/// for Save/Copy, so what you see is exactly what you get. Blur and redaction change the pixels themselves.
/// </summary>
internal static partial class EditorRenderer
{
    /// <summary>A bold typeface with the text's script: the default one, or a font that has Arabic letters.</summary>
    internal static SKTypeface TypefaceFor(string text)
    {
        foreach (var c in text)
        {
            if (!Wheel.Core.Ocr.OcrText.IsArabic(c))
                continue;
            var arabic = SKFontManager.Default.MatchCharacter(null, SKFontStyle.Bold, null, c);
            if (arabic is not null)
                return arabic;
            break;
        }

        var letter = System.Linq.Enumerable.FirstOrDefault(text, char.IsLetterOrDigit);
        return SKFontManager.Default.MatchCharacter("Arial", SKFontStyle.Bold, null, letter == default ? 'A' : letter) ?? SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
    }

    /// <summary>
    /// Draws text through HarfBuzz, which joins Arabic letters and orders right-to-left runs.
    /// False when shaping isn't available, so the caller can draw it plainly.
    /// </summary>
    internal static bool TryDrawShaped(SKCanvas canvas, string line, float x, float y, SKTypeface typeface, float size, SKColor edge, SKColor color, float edgeWidth)
    {
        try
        {
            DrawShaped(canvas, line, x, y, typeface, size, edge, color, edgeWidth);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeLoadException or MissingMethodException or System.IO.FileNotFoundException)
        {
            Log.Write(ex);
            return false;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void DrawShaped(SKCanvas canvas, string line, float x, float y, SKTypeface typeface, float size, SKColor edge, SKColor color, float edgeWidth)
    {
        using var outline = new SKPaint
        {
            Typeface = typeface,
            TextSize = size,
            IsAntialias = true,
            Color = edge,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = edgeWidth,
            StrokeJoin = SKStrokeJoin.Round,
        };
        using var fill = new SKPaint
        {
            Typeface = typeface,
            TextSize = size,
            IsAntialias = true,
            Color = color,
            Style = SKPaintStyle.Fill
        };
        // Each right-to-left or left-to-right run is shaped on its own, then placed left to right in screen order.
        foreach (var run in Wheel.Core.Editing.BidiRuns.Visual(line))
        {
            var face = FallbackFace(typeface, run.Text);
            using var shaper = new SkiaSharp.HarfBuzz.SKShaper(face);
            outline.Typeface = face;
            fill.Typeface = face;
            if (edgeWidth > 0 && edge.Alpha > 0)
                SkiaSharp.HarfBuzz.CanvasExtensions.DrawShapedText(canvas, shaper, run.Text, x, y, outline);
            SkiaSharp.HarfBuzz.CanvasExtensions.DrawShapedText(canvas, shaper, run.Text, x, y, fill);
            x += shaper.Shape(run.Text, fill).Width;
        }
    }

    /// <summary>The width a line takes when drawn shaped (mixed Arabic and English included).</summary>
    internal static float MeasureShaped(string line, SKTypeface typeface, float size)
    {
        try
        {
            return MeasureShapedCore(line, typeface, size);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TypeLoadException or MissingMethodException or System.IO.FileNotFoundException)
        {
            using var paint = new SKPaint
            {
                Typeface = typeface,
                TextSize = size
            };
            return paint.MeasureText(line);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static float MeasureShapedCore(string line, SKTypeface typeface, float size)
    {
        float width = 0;
        foreach (var run in Wheel.Core.Editing.BidiRuns.Visual(line))
        {
            var face = FallbackFace(typeface, run.Text);
            using var shaper = new SkiaSharp.HarfBuzz.SKShaper(face);
            using var paint = new SKPaint
            {
                Typeface = face,
                TextSize = size
            };
            width += shaper.Shape(run.Text, paint).Width;
        }

        return width;
    }

    private static SKTypeface FallbackFace(SKTypeface preferred, string text)
    {
        if (!System.Linq.Enumerable.Any(preferred.GetGlyphs(text), g => g == 0))
            return preferred;
        var face = TypefaceFor(text);
        return preferred.FontStyle.Weight < 600 ? SKTypeface.FromFamilyName(face.FamilyName, SKFontStyle.Normal) : face;
    }

    /// <summary>Shrinks the region to coarse blocks and scales it back up with no smoothing: the original detail is gone.</summary>
    private static void Pixelate(SKCanvas canvas, SKBitmap work, PixelRect region, int strength = 0)
    {
        if (region.Width < 2 || region.Height < 2)
            return;
        canvas.Flush();
        var block = strength > 0 ? strength : EditGeometry.BlurBlock(region);
        var src = new SKRectI((int)region.X, (int)region.Y, (int)Math.Ceiling(region.Right), (int)Math.Ceiling(region.Bottom));
        int sw = Math.Max(1, src.Width / block), sh = Math.Max(1, src.Height / block);
        using var small = new SKBitmap(new SKImageInfo(sw, sh, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var smallCanvas = new SKCanvas(small))
        using (var smooth = new SKPaint
        {
            FilterQuality = SKFilterQuality.Medium
        }

        )
        {
            smallCanvas.DrawBitmap(work, src, new SKRect(0, 0, sw, sh), smooth);
            smallCanvas.Flush();
        }

        using var blocky = new SKPaint
        {
            FilterQuality = SKFilterQuality.None
        };
        canvas.DrawBitmap(small, new SKRect(0, 0, sw, sh), src, blocky);
    }

    private static SKPaint Stroke(SKColor color, float width) => new()
    {
        Color = color,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = width,
        IsAntialias = true,
        StrokeCap = SKStrokeCap.Round,
        StrokeJoin = SKStrokeJoin.Round,
    };
    private static SKPaint Fill(SKColor color) => new()
    {
        Color = color,
        Style = SKPaintStyle.Fill,
        IsAntialias = true
    };
}
