using System;
using System.IO;
using System.Linq;
using SkiaSharp;
using Wheel.Core.Editing;

namespace Wheel.App;

internal static partial class EditorRenderer
{
    public static SKBitmap Render(SKBitmap source, EditState state)
    {
        var map = new EditorMap(source.Width, source.Height, state);
        if ((long)source.Width * source.Height > 100_000_000)
            throw new ArgumentException("The image is too large.");
        var work = new SKBitmap(new SKImageInfo(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        try
        {
            using (var canvas = new SKCanvas(work))
            {
                canvas.Clear(SKColors.Transparent);
                using var replacement = state.BaseImage is null ? null : DecodeEmbedded(state.BaseImage);
                using var paint = new SKPaint
                {
                    ColorFilter = Adjust(state.Adjustments),
                    FilterQuality = SKFilterQuality.High
                };
                canvas.DrawBitmap(replacement ?? source, new SKRect(0, 0, source.Width, source.Height), paint);
                canvas.Flush();
                foreach (var a in state.Annotations)
                    if (!a.Hidden)
                        DrawEnhanced(canvas, work, a, source.Width, source.Height);
            }

            if (state.Crop is not null || state.Rotation != 0 || state.FlipX || state.FlipY || state.OutputWidth is not null || state.OutputHeight is not null)
            {
                var transformed = new SKBitmap(new SKImageInfo((int)map.ContentWidth, (int)map.ContentHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(transformed))
                {
                    canvas.Clear(SKColors.Transparent);
                    canvas.Scale((float)(map.ContentWidth / map.RotatedWidth), (float)(map.ContentHeight / map.RotatedHeight));
                    canvas.Translate((float)map.RotatedWidth / 2, (float)map.RotatedHeight / 2);
                    canvas.RotateDegrees((float)state.Rotation);
                    canvas.Scale(state.FlipX ? -1 : 1, state.FlipY ? -1 : 1);
                    canvas.Translate((float)(-map.Crop.X - map.Crop.Width / 2), (float)(-map.Crop.Y - map.Crop.Height / 2));
                    canvas.ClipRect(new((float)map.Crop.X, (float)map.Crop.Y, (float)map.Crop.Right, (float)map.Crop.Bottom));
                    using var paint = new SKPaint
                    {
                        FilterQuality = SKFilterQuality.High,
                        IsAntialias = true
                    };
                    canvas.DrawBitmap(work, 0, 0, paint);
                }

                work.Dispose();
                work = transformed;
            }

            if (state.Frame is { } frame)
                work = AddFrame(work, frame);
            return work;
        }
        catch
        {
            work.Dispose();
            throw;
        }
    }

    internal static SKBitmap DecodeEmbedded(string data)
    {
        if (data.Length > 140_000_000)
            throw new InvalidDataException("Embedded image is too large.");
        var bytes = Convert.FromBase64String(data);
        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.Info.Width < 1 || codec.Info.Height < 1 || (long)codec.Info.Width * codec.Info.Height > 100_000_000)
            throw new InvalidDataException("Invalid embedded image.");
        return SKBitmap.Decode(codec) ?? throw new InvalidDataException("Invalid embedded image.");
    }

    internal static void ValidateAssets(EditState state)
    {
        foreach (var data in state.Annotations.Select(a => a.ImageData).Append(state.BaseImage).Where(s => s is not null).Distinct())
        {
            using var image = DecodeEmbedded(data!);
        }
    }

    private static SKColorFilter Adjust(ImageAdjustments a)
    {
        float sat = a.Grayscale ? 0 : (float)(1 + Math.Clamp(a.Saturation, -100, 100) / 100);
        var contrast = 1 + Math.Clamp(a.Contrast, -100, 100) / 100;
        var gain = (float)(contrast * Math.Pow(2, Math.Clamp(a.Exposure, -3, 3)));
        var off = (float)(Math.Clamp(a.Brightness, -100, 100) * 2.55 + 128 * (1 - contrast));
        var warm = (float)Math.Clamp(a.Temperature, -100, 100) * 0.65f;
        var r = 0.2126f * (1 - sat);
        var g = 0.7152f * (1 - sat);
        var b = 0.0722f * (1 - sat);
        return SKColorFilter.CreateColorMatrix([(r + sat) * gain, g * gain, b * gain, 0, off + warm, r * gain, (g + sat) * gain, b * gain, 0, off, r * gain, g * gain, (b + sat) * gain, 0, off - warm, 0, 0, 0, 1, 0]);
    }

    private static SKBitmap AddFrame(SKBitmap image, FrameStyle style)
    {
        var l = Frames.Layout(image.Width, image.Height, style);
        var result = new SKBitmap(new SKImageInfo((int)l.Width, (int)l.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(result))
        {
            using var background = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new(0, 0), new(result.Width, result.Height), [new(style.FromArgb), new(style.ToArgb)], null, SKShaderTileMode.Clamp)
            };
            c.DrawRect(0, 0, result.Width, result.Height, background);
            var box = new SKRoundRect(SKRect.Create((float)l.ContentX, (float)l.ContentY, image.Width, image.Height), (float)l.Radius, (float)l.Radius);
            if (l.Shadow > 0)
            {
                using var shadow = new SKPaint
                {
                    Color = new(0, 0, 0, 85),
                    IsAntialias = true,
                    MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)Math.Max(1, l.Shadow / 2))
                };
                c.Save();
                c.Translate(0, (float)l.Shadow * 0.4f);
                c.DrawRoundRect(box, shadow);
                c.Restore();
            }

            c.Save();
            c.ClipRoundRect(box, SKClipOperation.Intersect, true);
            c.DrawBitmap(image, (float)l.ContentX, (float)l.ContentY);
            c.Restore();
        }

        image.Dispose();
        return result;
    }

    private static void DrawEnhanced(SKCanvas c, SKBitmap work, Annotation a, int width, int height)
    {
        var opacity = (byte)Math.Clamp((int)(255 * a.Opacity), 0, 255);
        var original = new SKColor(a.ColorArgb);
        var color = original.WithAlpha((byte)(original.Alpha * opacity / 255));
        var size = (float)(a.Size > 0 ? a.Size : EditGeometry.StrokeWidth(width, height));
        using var line = Stroke(color, size);
        if (a.Dashed)
            line.PathEffect = SKPathEffect.CreateDash([size * 3, size * 2], 0);
        var b = a.Bounds.ClampTo(width, height);
        var raw = a.Bounds;
        var rect = new SKRect((float)raw.X, (float)raw.Y, (float)raw.Right, (float)raw.Bottom);
        switch (a.Tool)
        {
            case EditTool.Line:
            case EditTool.Arrow:
                c.DrawLine((float)a.X1, (float)a.Y1, (float)a.X2, (float)a.Y2, line);
                if (a.Tool == EditTool.Arrow)
                {
                    void Head(double x1, double y1, double x2, double y2)
                    {
                        var (l, r) = EditGeometry.ArrowHead(x1, y1, x2, y2, size * 5);
                        using var p = new SKPath();
                        p.MoveTo((float)x2, (float)y2);
                        p.LineTo((float)l.X, (float)l.Y);
                        if (a.ArrowStyle == "open")
                        {
                            p.MoveTo((float)x2, (float)y2);
                            p.LineTo((float)r.X, (float)r.Y);
                            c.DrawPath(p, line);
                        }
                        else
                        {
                            p.LineTo((float)r.X, (float)r.Y);
                            p.Close();
                            using var fill = Fill(color);
                            c.DrawPath(p, fill);
                        }
                    }

                    Head(a.X1, a.Y1, a.X2, a.Y2);
                    if (a.ArrowStyle == "both")
                        Head(a.X2, a.Y2, a.X1, a.Y1);
                }

                break;
            case EditTool.Rectangle:
            case EditTool.Ellipse:
            case EditTool.Callout:
                if (a.FillArgb is { } fc)
                {
                    using var fill = Fill(new SKColor(fc).WithAlpha((byte)(new SKColor(fc).Alpha * opacity / 255)));
                    if (a.Tool == EditTool.Ellipse)
                        c.DrawOval(rect, fill);
                    else
                        c.DrawRoundRect(rect, size, size, fill);
                }

                if (a.Outline)
                {
                    if (a.Tool == EditTool.Ellipse)
                        c.DrawOval(rect, line);
                    else
                        c.DrawRoundRect(rect, size, size, line);
                }

                if (a.Tool == EditTool.Callout)
                {
                    using var tail = new SKPath();
                    tail.MoveTo(rect.Left + rect.Width * 0.2f, rect.Bottom);
                    tail.LineTo(rect.Left + rect.Width * 0.15f, rect.Bottom + 20);
                    tail.LineTo(rect.Left + rect.Width * 0.4f, rect.Bottom);
                    c.DrawPath(tail, line);
                    c.Save();
                    c.ClipRect(rect);
                    DrawText(c, a with { X1 = a.X1 + 8, Y1 = a.Y1 + 6, X2 = a.X2 - 8 }, color, width, height);
                    c.Restore();
                }

                break;
            case EditTool.Pen:
            case EditTool.Brush:
            case EditTool.Erase:
                if (a.Points is not { Count: >= 2 } pts)
                    break;
                if (a.Tool == EditTool.Erase)
                {
                    line.BlendMode = SKBlendMode.DstOut;
                    line.Color = SKColors.Black.WithAlpha(opacity);
                }

                if (a.Tool == EditTool.Brush)
                    line.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(1, size * 0.3f));
                if (a.Pressures is { } pressure && pressure.Count == pts.Count / 2 && pts.Count >= 4)
                {
                    for (var i = 2; i < pts.Count; i += 2)
                    {
                        line.StrokeWidth = Math.Max(0.5f, size * (float)Math.Clamp((pressure[i / 2 - 1] + pressure[i / 2]) / 2, 0.05, 1));
                        c.DrawLine((float)pts[i - 2], (float)pts[i - 1], (float)pts[i], (float)pts[i + 1], line);
                    }
                }
                else
                {
                    using var path = new SKPath();
                    path.MoveTo((float)pts[0], (float)pts[1]);
                    for (var i = 2; i + 3 < pts.Count; i += 2)
                        path.QuadTo((float)pts[i], (float)pts[i + 1], (float)(pts[i] + pts[i + 2]) / 2, (float)(pts[i + 1] + pts[i + 3]) / 2);
                    if (pts.Count >= 4)
                        path.LineTo((float)pts[^2], (float)pts[^1]);
                    else
                        path.LineTo((float)pts[0] + 0.01f, (float)pts[1]);
                    c.DrawPath(path, line);
                }

                break;
            case EditTool.Highlight:
                using (var paint = Fill(color.WithAlpha((byte)(96 * a.Opacity))))
                    c.DrawRect(rect, paint);
                break;
            case EditTool.Text:
                DrawText(c, a, color, width, height);
                break;
            case EditTool.Blur:
                Pixelate(c, work, b, (int)Math.Max(2, a.Strength));
                break;
            case EditTool.SoftBlur:
                c.Flush();
                using (var copy = work.Copy())
                using (var paint = new SKPaint
                {
                    ImageFilter = SKImageFilter.CreateBlur((float)a.Strength, (float)a.Strength)
                }

                )
                {
                    c.Save();
                    c.ClipRect(rect);
                    c.DrawBitmap(copy, 0, 0, paint);
                    c.Restore();
                }

                break;
            case EditTool.Image:
                if (a.ImageData is not null)
                {
                    using var image = DecodeEmbedded(a.ImageData);
                    using var paint = new SKPaint
                    {
                        Color = SKColors.White.WithAlpha(opacity),
                        FilterQuality = SKFilterQuality.High
                    };
                    c.DrawBitmap(image, rect, paint);
                }

                break;
            case EditTool.Step:
                var radius = a.Size > 0 ? Math.Max(12, size * 5) : (float)EditGeometry.StepRadius(width, height);
                using (var fill = Fill(color))
                    c.DrawCircle((float)a.X1, (float)a.Y1, radius, fill);
                using (var text = new SKPaint
                {
                    Typeface = TypefaceFor("1"),
                    TextSize = radius * 1.2f,
                    Color = SKColors.White.WithAlpha(opacity),
                    IsAntialias = true
                }

                )
                {
                    var number = a.Number.ToString();
                    c.DrawText(number, (float)a.X1 - text.MeasureText(number) / 2, (float)a.Y1 + radius * 0.42f, text);
                }

                break;
            case EditTool.Redact:
                using (var paint = Fill(SKColors.Black))
                    c.DrawRect(new SKRect((float)b.X, (float)b.Y, (float)b.Right, (float)b.Bottom), paint);
                break;
        }

        c.Flush();
    }

    private static void DrawText(SKCanvas c, Annotation a, SKColor color, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(a.Text))
            return;
        var size = (float)(a.FontSize > 0 ? a.FontSize : a.Size > 0 ? Math.Max(16, a.Size * 6) : EditGeometry.FontSize(width, height));
        var lines = a.Text.Split('\n');
        var faces = lines.Select(text =>
        {
            var f = a.FontFamily == "sans-serif" ? TypefaceFor(text) : SKTypeface.FromFamilyName(a.FontFamily, a.Bold ? SKFontStyle.Bold : SKFontStyle.Normal);
            return !a.Bold && a.FontFamily == "sans-serif" ? SKTypeface.FromFamilyName(f.FamilyName, SKFontStyle.Normal) : f;
        }).ToArray();
        var widths = lines.Select((l, i) => MeasureShaped(l, faces[i], size)).ToArray();
        var boxWidth = a.X2 > a.X1 ? (float)(a.X2 - a.X1) : widths.Max();
        if (a.TextBackground is { } bg)
        {
            using var fill = Fill(new SKColor(bg).WithAlpha((byte)(new SKColor(bg).Alpha * a.Opacity)));
            c.DrawRoundRect((float)a.X1 - 4, (float)a.Y1 - 3, boxWidth + 8, lines.Length * size * 1.3f + 6, 4, 4, fill);
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var x = (float)a.X1 + (a.Alignment == "center" ? (boxWidth - widths[i]) / 2 : a.Alignment == "right" ? boxWidth - widths[i] : 0);
            var y = (float)a.Y1 + size + i * size * 1.3f;
            if (!TryDrawShaped(c, lines[i], x, y, faces[i], size, new SKColor(0, 0, 0, 100), color, Math.Max(1, size / 12)))
            {
                using var paint = new SKPaint
                {
                    Typeface = faces[i],
                    TextSize = size,
                    Color = color,
                    IsAntialias = true
                };
                c.DrawText(lines[i], x, y, paint);
            }
        }
    }
}
