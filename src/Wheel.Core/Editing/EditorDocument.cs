using System.Text.Json;
using System.Text.Json.Serialization;
using Wheel.Core.Files;

namespace Wheel.Core.Editing;

public sealed record ImageAdjustments(double Brightness = 0, double Contrast = 0, double Saturation = 0, double Exposure = 0, double Temperature = 0, bool Grayscale = false);
/// <summary>The exact image-to-output mapping shared by hit testing, handles and rendering.</summary>
public sealed class EditorMap
{
    public PixelRect Crop { get; }
    public double RotatedWidth { get; }
    public double RotatedHeight { get; }
    public double ContentWidth { get; }
    public double ContentHeight { get; }
    public FrameLayout Frame { get; }

    private readonly EditState _state;
    private readonly double _cos, _sin;
    public EditorMap(int width, int height, EditState state)
    {
        if (width < 1 || height < 1 || !double.IsFinite(state.Rotation))
            throw new ArgumentException("Invalid image geometry.");
        _state = state;
        Crop = state.Crop?.ClampTo(width, height) ?? new(0, 0, width, height);
        if (!double.IsFinite(Crop.X + Crop.Y + Crop.Width + Crop.Height) || Crop.Width < 1 || Crop.Height < 1)
            throw new ArgumentException("The crop must contain pixels.");
        var radians = state.Rotation * Math.PI / 180;
        _cos = Math.Cos(radians);
        _sin = Math.Sin(radians);
        RotatedWidth = Math.Ceiling(Math.Abs(Crop.Width * _cos) + Math.Abs(Crop.Height * _sin) - 1e-8);
        RotatedHeight = Math.Ceiling(Math.Abs(Crop.Width * _sin) + Math.Abs(Crop.Height * _cos) - 1e-8);
        ContentWidth = state.OutputWidth ?? RotatedWidth;
        ContentHeight = state.OutputHeight ?? RotatedHeight;
        if (ContentWidth < 1 || ContentHeight < 1 || ContentWidth > 30000 || ContentHeight > 30000 || ContentWidth * ContentHeight > 100_000_000)
            throw new ArgumentException("The output is too large (maximum 100 megapixels).");
        Frame = state.Frame is { } style ? Frames.Layout(ContentWidth, ContentHeight, style) : new(ContentWidth, ContentHeight, 0, 0, 0);
        if (!double.IsFinite(Frame.Width + Frame.Height + Frame.Radius + Frame.Shadow) || Frame.Width < ContentWidth || Frame.Height < ContentHeight || Frame.Width * Frame.Height > 100_000_000)
            throw new ArgumentException("The framed output is too large.");
    }

    public (double X, double Y) Forward(double x, double y)
    {
        x -= Crop.X;
        y -= Crop.Y;
        if (_state.FlipX)
            x = Crop.Width - x;
        if (_state.FlipY)
            y = Crop.Height - y;
        x -= Crop.Width / 2;
        y -= Crop.Height / 2;
        return (((x * _cos - y * _sin) + RotatedWidth / 2) * ContentWidth / RotatedWidth + Frame.ContentX, ((x * _sin + y * _cos) + RotatedHeight / 2) * ContentHeight / RotatedHeight + Frame.ContentY);
    }

    public (double X, double Y) Inverse(double x, double y)
    {
        x = (x - Frame.ContentX) * RotatedWidth / ContentWidth - RotatedWidth / 2;
        y = (y - Frame.ContentY) * RotatedHeight / ContentHeight - RotatedHeight / 2;
        var ox = x * _cos + y * _sin + Crop.Width / 2;
        var oy = -x * _sin + y * _cos + Crop.Height / 2;
        if (_state.FlipX)
            ox = Crop.Width - ox;
        if (_state.FlipY)
            oy = Crop.Height - oy;
        return (ox + Crop.X, oy + Crop.Y);
    }
}

public static class EditObjects
{
    public static PixelRect Bounds(Annotation a)
    {
        if (a.Tool is EditTool.Text or EditTool.Step && a.Bounds.Width < 1)
        {
            var size = a.FontSize > 0 ? a.FontSize : a.Size > 0 ? a.Size * 6 : 24;
            var lines = (a.Text ?? "").Split('\n');
            return a.Tool == EditTool.Step ? new(a.X1 - size, a.Y1 - size, size * 2, size * 2) : new(a.X1, a.Y1, Math.Max(size, lines.Max(l => l.Length) * size * 0.7), lines.Length * size * 1.3);
        }

        return a.Bounds;
    }

    public static Annotation Transform(Annotation a, double sx, double sy, double dx, double dy) => a with
    {
        X1 = a.X1 * sx + dx,
        Y1 = a.Y1 * sy + dy,
        X2 = a.X2 * sx + dx,
        Y2 = a.Y2 * sy + dy,
        Points = a.Points?.Select((v, i) => v * (i % 2 == 0 ? sx : sy) + (i % 2 == 0 ? dx : dy)).ToArray(),
        Size = a.Size * Math.Sqrt(Math.Abs(sx * sy)),
        FontSize = a.FontSize * Math.Sqrt(Math.Abs(sx * sy)),
    };
    public static Annotation Move(Annotation a, double dx, double dy) => Transform(a, 1, 1, dx, dy);
    public static PixelRect Union(IEnumerable<Annotation> objects)
    {
        var bounds = objects.Select(Bounds).ToArray();
        if (bounds.Length == 0)
            return default;
        var x = bounds.Min(b => b.X);
        var y = bounds.Min(b => b.Y);
        return new(x, y, bounds.Max(b => b.Right) - x, bounds.Max(b => b.Bottom) - y);
    }

    public static bool Hit(Annotation a, double x, double y, double tolerance)
    {
        if (a.Hidden || a.Locked)
            return false;
        var b = Bounds(a);
        if (x < b.X - tolerance || x > b.Right + tolerance || y < b.Y - tolerance || y > b.Bottom + tolerance)
            return false;
        if (a.Points is { Count: >= 4 } pts)
        {
            for (var i = 2; i < pts.Count; i += 2)
                if (Distance(x, y, pts[i - 2], pts[i - 1], pts[i], pts[i + 1]) <= Math.Max(tolerance, a.Size / 2))
                    return true;
            return false;
        }

        if (a.Tool is EditTool.Line or EditTool.Arrow)
            return Distance(x, y, a.X1, a.Y1, a.X2, a.Y2) <= Math.Max(tolerance, a.Size / 2);
        return true;
    }

    private static double Distance(double x, double y, double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var t = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / Math.Max(1e-10, dx * dx + dy * dy), 0, 1);
        return Math.Sqrt(Math.Pow(x - ax - t * dx, 2) + Math.Pow(y - ay - t * dy, 2));
    }

    public static (double X, double Y) Constrain(double x, double y, double x2, double y2, bool square)
    {
        var dx = x2 - x;
        var dy = y2 - y;
        if (square)
        {
            var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return (x + Math.CopySign(side, dx), y + Math.CopySign(side, dy));
        }

        var angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
        var length = Math.Sqrt(dx * dx + dy * dy);
        return (x + Math.Cos(angle) * length, y + Math.Sin(angle) * length);
    }
}

public sealed record EditorProject(int Version, string SourceName, string SourceImage, EditState State);
public sealed record EditorPreset(int Width, int Height, EditState State);
/// <summary>Self-contained documents: no external paths, URLs or automatic resource fetching.</summary>
public static class EditorDocuments
{
    public const long MaxBytes = 150L * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        MaxDepth = 48,
        NumberHandling = JsonNumberHandling.Strict
    };
    public static void Save(string path, EditorProject project)
    {
        Validate(project);
        var json = JsonSerializer.Serialize(project, Options);
        if (json.Length > MaxBytes)
            throw new InvalidDataException("The project is too large.");
        SafeFile.WriteAllText(path, json);
    }

    public static EditorProject Load(string path)
    {
        if (new FileInfo(path).Length > MaxBytes)
            throw new InvalidDataException("The project is too large.");
        try
        {
            var project = JsonSerializer.Deserialize<EditorProject>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("Empty project.");
            Validate(project);
            return project;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid editor project.", ex);
        }
    }

    public static string PresetJson(EditorPreset preset)
    {
        ValidatePreset(preset);
        var json = JsonSerializer.Serialize(preset, Options);
        if (json.Length > MaxBytes)
            throw new InvalidDataException("The preset is too large.");
        return json;
    }

    public static EditorPreset ReadPreset(string json)
    {
        if (json.Length > MaxBytes)
            throw new InvalidDataException("The preset is too large.");
        try
        {
            var preset = JsonSerializer.Deserialize<EditorPreset>(json, Options) ?? throw new InvalidDataException("Invalid preset.");
            ValidatePreset(preset);
            return preset;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid editor preset.", ex);
        }
    }

    public static void ValidatePreset(EditorPreset preset)
    {
        if (preset.Width < 1 || preset.Height < 1 || preset.Width > 30000 || preset.Height > 30000 || (long)preset.Width * preset.Height > 100000000)
            throw new InvalidDataException("Invalid preset dimensions.");
        Validate(new EditorProject(1, "preset", "AA==", preset.State));
    }

    public static void Validate(EditorProject project)
    {
        if (project.Version != 1 || project.State is null || project.SourceName is null || string.IsNullOrEmpty(project.SourceImage) || project.State.Annotations is null || project.State.Adjustments is null)
            throw new InvalidDataException("Unsupported or incomplete editor project.");
        if (project.State.Annotations.Count > 10000)
            throw new InvalidDataException("Too many objects.");
        static void Finite(params double[] values)
        {
            if (values.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e8))
                throw new InvalidDataException("Invalid document dimensions.");
        }

        var s = project.State;
        Finite(s.Rotation);
        Finite(s.Adjustments.Brightness, s.Adjustments.Contrast, s.Adjustments.Saturation, s.Adjustments.Exposure, s.Adjustments.Temperature);
        if (s.Crop is { } crop)
            Finite(crop.X, crop.Y, crop.Width, crop.Height);
        if (s.Frame is { } f)
        {
            Finite(f.Padding ?? 0, f.Radius ?? 0, f.Shadow ?? 0, f.AspectRatio ?? 1);
            if (f.Padding < 0 || f.Padding > 2000 || f.Radius < 0 || f.Shadow < 0 || f.Shadow > 200 || f.AspectRatio <= 0)
                throw new InvalidDataException("Invalid frame.");
        }

        var ids = new HashSet<string>();
        foreach (var a in s.Annotations)
        {
            if (a is null || !Enum.IsDefined(a.Tool))
                throw new InvalidDataException("Invalid object.");
            if (string.IsNullOrEmpty(a.Id) || !ids.Add(a.Id) || a.Text?.Length > 100000)
                throw new InvalidDataException("Invalid object identity or text.");
            Finite(a.X1, a.Y1, a.X2, a.Y2, a.Size, a.Opacity, a.FontSize, a.Strength);
            if (a.Size < 0 || a.Size > 2000 || a.FontSize < 0 || a.FontSize > 4000 || a.Opacity < 0 || a.Opacity > 1 || a.Strength < 0 || a.Strength > 200)
                throw new InvalidDataException("Invalid object style.");
            if (a.Points is { } points)
            {
                if (points.Count % 2 != 0 || points.Count > 400000)
                    throw new InvalidDataException("Invalid pen path.");
                foreach (var v in points)
                    Finite(v);
            }

            if (a.Pressures is { } pressures)
            {
                if (a.Points is null || pressures.Count != a.Points.Count / 2)
                    throw new InvalidDataException("Invalid pen pressure.");
                foreach (var v in pressures)
                {
                    Finite(v);
                    if (v < 0 || v > 1)
                        throw new InvalidDataException("Invalid pen pressure.");
                }
            }
        }
    }
}
