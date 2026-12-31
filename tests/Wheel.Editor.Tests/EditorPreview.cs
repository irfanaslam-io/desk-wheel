using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using SkiaSharp;
using Wheel.App;
using Wheel.App.Platform;

/// <summary>Interactive validation with the real platform services, separate from the offscreen test runner.</summary>
public sealed class EditorPreview : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Ui.Install(this, "dark");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        var image = new SKBitmap(new SKImageInfo(1000, 600, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(image))
        {
            canvas.Clear(new SKColor(235, 240, 248));
            using var card = new SKPaint
            {
                Color = new SKColor(255, 255, 255),
                IsAntialias = true
            };
            canvas.DrawRoundRect(80, 80, 840, 440, 24, 24, card);
            using var title = new SKPaint
            {
                Typeface = EditorRenderer.TypefaceFor("Desk Wheel"),
                TextSize = 42,
                Color = new SKColor(35, 45, 65),
                IsAntialias = true
            };
            canvas.DrawText("Desk Wheel image editor", 120, 160, title);
            title.TextSize = 24;
            canvas.DrawText("Draw, annotate, adjust and export", 120, 210, title);
            using var gradient = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new(120, 260), new(880, 440), [new(0xFFE8622C), new(0xFF3D8BFD)], null, SKShaderTileMode.Clamp)
            };
            canvas.DrawRoundRect(120, 260, 760, 180, 20, 20, gradient);
        }

        var folder = Path.Combine(Path.GetTempPath(), "DeskWheel editor preview");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "sample.png");
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
            File.WriteAllBytes(path, data.ToArray());
        var platform = IPlatform.Create();
        desktop.MainWindow = new EditorWindow(path, image, platform, (title, message) => Console.WriteLine(title + ": " + message));
        desktop.Exit += (_, _) => platform.Dispose();
        base.OnFrameworkInitializationCompleted();
    }
}
