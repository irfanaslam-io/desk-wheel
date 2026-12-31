using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using SkiaSharp;
using Wheel.App;
using Wheel.Core;
using Wheel.Core.Editing;
using Rect = Wheel.Core.Editing.PixelRect;

if (args.Contains("--preview") || AppContext.BaseDirectory.Contains("Desk Wheel Editor Preview.app", StringComparison.Ordinal))
{
    AppBuilder.Configure<EditorPreview>().UsePlatformDetect().With(new MacOSPlatformOptions { ShowInDock = true }).StartWithClassicDesktopLifetime(args);
    return;
}

AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
Application.Current!.Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
Ui.Install(Application.Current!, "dark");
var root = Path.Combine(Path.GetTempPath(), "desk-wheel-editor-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Console.WriteLine($"Editor tests on .NET {Environment.Version}");
int count = 0;
void Check(bool value, string name)
{
    if (!value)
        throw new Exception(name);
    count++;
    Console.WriteLine("PASS " + name);
}

void Near(double a, double b, string name) => Check(Math.Abs(a - b) < 1e-5, name);
using var source = new SKBitmap(new SKImageInfo(800, 400, SKColorType.Bgra8888, SKAlphaType.Premul));
using (var c = new SKCanvas(source))
{
    c.Clear(SKColors.Red);
    using var p = new SKPaint
    {
        Color = SKColors.Blue
    };
    c.DrawRect(400, 0, 400, 400, p);
}

var baseData = Convert.ToBase64String(source.Encode(SKEncodedImageFormat.Png, 100).ToArray());
foreach (var angle in new[]
{
    0,
    90,
    180,
    270,
    37
}

)
    foreach (var flip in new[]
    {
        false,
        true
    }

    )
    {
        var state = EditState.Empty with
        {
            Crop = new Rect(20, 30, 700, 300),
            Rotation = angle,
            FlipX = flip,
            OutputWidth = 360,
            OutputHeight = 220,
            Frame = Frames.Presets[0] with
            {
                AspectRatio = 1,
                Padding = 25
            }
        };
        var map = new EditorMap(800, 400, state);
        var p = map.Forward(123, 145);
        var q = map.Inverse(p.X, p.Y);
        Near(123, q.X, $"map x round trip {angle}/{flip}");
        Near(145, q.Y, $"map y round trip {angle}/{flip}");
        using var image = EditorRenderer.Render(source, state);
        Check(image.Width == image.Height, "frame aspect remains square");
    }

using (var rotated = EditorRenderer.Render(source, EditState.Empty with { Rotation = 90 }))
{
    Check(rotated.Width == 400 && rotated.Height == 800, "90-degree export dimensions");
    Check(rotated.GetPixel(200, 100).Red > 240 && rotated.GetPixel(200, 700).Blue > 240, "rotation preserves expected pixel positions");
}

using (var flipped = EditorRenderer.Render(source, EditState.Empty with { FlipX = true }))
    Check(flipped.GetPixel(100, 200).Blue > 240, "horizontal flip changes pixels");
var rectangle = new Annotation(EditTool.Rectangle, 30, 30, 200, 180, 0xFF0000FF, Size: 5)
{
    FillArgb = 0xFF0000FF,
    Opacity = 0.5
};
using (var blend = EditorRenderer.Render(source, EditState.Empty.With(rectangle)))
{
    var p = blend.GetPixel(100, 100);
    Check(p.Red > 100 && p.Red < 160 && p.Blue > 100 && p.Blue < 160, "shape opacity blends pixels");
}

var erase = Annotation.Freehand([(100d, 0d), (100d, 399d)], 0xFF000000, 30) with
{
    Tool = EditTool.Erase
};
using (var erased = EditorRenderer.Render(source, EditState.Empty.With(erase)))
{
    Check(erased.GetPixel(100, 200).Alpha == 0, "pixel eraser removes image alpha");
    Check(erased.GetPixel(40, 200).Alpha == 255, "eraser preserves neighboring pixels");
}

var pen = Annotation.Freehand([(20d, 50d), (200d, 50d), (380d, 50d)], 0xFF00FF00, 30) with
{
    Pressures = [0.1, 0.1, 1]
};
using (var ink = EditorRenderer.Render(source, EditState.Empty.With(pen)))
{
    Check(ink.GetPixel(100, 58).Green < 100 && ink.GetPixel(300, 54).Green > 100, "pressure affects stroke width");
}

foreach (var tool in new[]
{
    EditTool.Pen,
    EditTool.Brush,
    EditTool.Line,
    EditTool.Arrow,
    EditTool.Rectangle,
    EditTool.Ellipse,
    EditTool.Highlight,
    EditTool.Text,
    EditTool.Step,
    EditTool.Blur,
    EditTool.SoftBlur,
    EditTool.Redact,
    EditTool.Callout,
    EditTool.Image
}

)
{
    var a = new Annotation(tool, 30, 30, 220, 180, 0xFF00FF00, "Hello\nمرحبا", 1, 4)
    {
        FontSize = 25,
        FillArgb = 0x44FFFFFF,
        ImageData = tool == EditTool.Image ? baseData : null,
        Points = tool is EditTool.Pen or EditTool.Brush ? [30d, 30d, 120d, 90d, 220d, 180d] : null
    };
    using var rendered = EditorRenderer.Render(source, EditState.Empty.With(a));
    Check(rendered.Width == 800 && rendered.Height == 400, "render " + tool);
}

Check(source.GetPixel(100, 200).Alpha == 255 && source.GetPixel(100, 200).Red == 255, "source pixels remain untouched");
using (var alpha = EditorRenderer.Render(source, EditState.Empty.With(erase)))
    foreach (var format in new[]
    {
        "PNG",
        "JPEG",
        "WebP"
    }

    )
    {
        var bytes = EditorWindow.EncodeExport(alpha, format, 85, 400, 200);
        using var decoded = SKBitmap.Decode(bytes);
        Check(decoded.Width == 400 && decoded.Height == 200, "encode " + format + " dimensions");
        Check(format == "JPEG" ? decoded.GetPixel(50, 100).Red > 235 && decoded.GetPixel(50, 100).Green > 235 : decoded.GetPixel(50, 100).Alpha < 20, "encode " + format + " transparency policy");
    }

var docState = EditState.Empty.With(rectangle).With(pen).With(new(EditTool.Image, 50, 50, 100, 100, 0xFFFFFFFF) { ImageData = baseData, Locked = true, GroupId = "g" }) with
{
    Rotation = 37,
    Adjustments = new(10, 20, -10, 1, 20)
};
var project = new EditorProject(1, "sample.png", baseData, docState);
var path = Path.Combine(root, "test.dwedit");
EditorDocuments.Save(path, project);
var loaded = EditorDocuments.Load(path);
Check(loaded.State.Annotations.Select(a => a.Id).SequenceEqual(docState.Annotations.Select(a => a.Id)), "project preserves object identities");
Check(loaded.State.Annotations.Last().ImageData == baseData && loaded.State.Annotations.Last().Locked, "project embeds overlays and locking");
Check(loaded.State.Adjustments == docState.Adjustments, "project preserves adjustments");
using (var image = EditorRenderer.Render(EditorRenderer.DecodeEmbedded(loaded.SourceImage), loaded.State))
    Check(image.Width > 0, "loaded project renders");
try
{
    EditorDocuments.Validate(project with { State = docState with { Annotations = [rectangle, rectangle] } });
    throw new Exception("duplicate identity accepted");
}
catch (InvalidDataException)
{
    Check(true, "reject duplicate object identities");
}

try
{
    _ = new EditorMap(800, 400, EditState.Empty with { OutputWidth = 30000, OutputHeight = 30000 });
    throw new Exception("oversized output accepted");
}
catch (ArgumentException)
{
    Check(true, "reject oversized output allocation");
}

var moved = EditObjects.Move(pen, 10, 20);
Check(moved.Points![0] == 30 && moved.Points[1] == 70, "moving pen transforms its path");
Check(!EditObjects.Hit(pen with { Locked = true }, 50, 50, 10), "locked marks cannot be hit");
Check(EditObjects.Hit(pen, 100, 50, 10), "pen path hit testing");
var history = new EditHistory();
history.Apply(docState);
history.Undo();
Check(history.Current == EditState.Empty, "undo document edit");
history.Redo();
Check(history.Current == docState, "redo document edit");
object? Get(object o, string name) => o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(o);
void Invoke(object o, string name, params object?[] args) => o.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)!.Invoke(o, args);
var platform = new FakePlatform();
var notices = new List<string>();
var window = new EditorWindow(Path.Combine(root, "source.png"), source.Copy(), platform, (a, b) => notices.Add(a + ": " + b));
window.Show();
Dispatcher.UIThread.RunJobs();
var surface = (Canvas)Get(window, "_surface")!;
Point At(double x, double y)
{
    var p = (Point)window.GetType().GetMethod("ToView", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [x, y])!;
    return surface.TranslatePoint(p, window)!.Value;
}

void Drag(double ax, double ay, double bx, double by, RawInputModifiers modifiers = RawInputModifiers.None)
{
    window.MouseDown(At(ax, ay), MouseButton.Left, modifiers);
    window.MouseMove(At((ax + bx) / 2, (ay + by) / 2), modifiers);
    window.MouseMove(At(bx, by), modifiers);
    window.MouseUp(At(bx, by), MouseButton.Left, modifiers);
    Dispatcher.UIThread.RunJobs();
}

Invoke(window, "SelectTool", EditTool.Pen);
Drag(40, 40, 200, 150);
Check(window.History.Current.Annotations.Last().Tool == EditTool.Pen && window.History.Current.Annotations.Last().Points!.Count >= 4, "real Avalonia pen gesture creates one path");
Check(window.History.CanUndo, "pen gesture is undoable");
Invoke(window, "Undo");
Check(window.History.Current.Annotations.Count == 0, "one undo removes complete pen stroke");
Invoke(window, "Redo");
Invoke(window, "SelectTool", EditTool.Rectangle);
Drag(250, 50, 350, 160);
Check(window.History.Current.Annotations.Count == 2, "rectangle drag appends mark");
Invoke(window, "SelectTool", EditTool.Select);
window.MouseDown(At(300, 100), MouseButton.Left);
window.MouseUp(At(300, 100), MouseButton.Left);
Check(((HashSet<string>)Get(window, "_selected")!).Count == 1, "click selects an existing mark");
Drag(300, 100, 350, 130);
Check(window.History.Current.Annotations.Last().X1 > 250, "drag moves selected object");
Invoke(window, "Duplicate");
Check(window.History.Current.Annotations.Count == 3, "duplicate selection");
Invoke(window, "DeleteSelected");
Check(window.History.Current.Annotations.Count == 2, "delete selection");
Invoke(window, "SelectTool", EditTool.Crop);
Drag(30, 30, 600, 300);
Check(window.History.Current.Crop is { Width: > 500 }, "crop gesture commits image coordinates");
Invoke(window, "Undo");
Invoke(window, "SelectTool", EditTool.Text);
window.MouseDown(At(100, 200), MouseButton.Left);
window.MouseUp(At(100, 200), MouseButton.Left);
var typing = (TextBox)Get(window, "_typing")!;
typing.Text = "Line one\nمرحبا";
Invoke(window, "CommitTyping");
Check(window.History.Current.Annotations.Last().Text!.Contains('\n'), "multiline annotation text commits");
void AwaitUi(Task task)
{
    for (var i = 0; i < 1000 && !task.IsCompleted; i++)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(5);
    }

    Check(task.IsCompleted, "asynchronous editor action completes");
    task.GetAwaiter().GetResult();
}

Task ActionTask(string name, params object?[] args) => (Task)window.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args)!;
Invoke(window, "SelectTool", EditTool.Select);
window.MouseDown(At(350, 130), MouseButton.Left);
window.MouseUp(At(350, 130), MouseButton.Left);
var beforeResize = window.History.Current.Annotations.First(a => a.Tool == EditTool.Rectangle).Bounds;
Drag(beforeResize.Right, beforeResize.Bottom, beforeResize.Right + 50, beforeResize.Bottom + 40);
Check(window.History.Current.Annotations.First(a => a.Tool == EditTool.Rectangle).Bounds.Width > beforeResize.Width, "selection corner resizes existing annotation");
Invoke(window, "Undo");
platform.Content = new(null, Convert.FromBase64String(baseData), null, 800, 400);
AwaitUi(ActionTask("PasteImage"));
Check(window.History.Current.Annotations.Last().Tool == EditTool.Image && window.History.Current.Annotations.Last().ImageData == baseData, "clipboard image becomes embedded overlay");
AwaitUi(ActionTask("Copy"));
Check(platform.Copied is { Length: > 20 }, "copy delivers a flattened PNG");
using (var copied = SKBitmap.Decode(platform.Copied))
    Check(copied.Width == 800 && copied.Height == 400, "copy preserves output dimensions independently of viewport");
Invoke(window, "Undo");
Invoke(window, "SelectTool", EditTool.Pen);
var nmarks = window.History.Current.Annotations.Count;
window.MouseDown(At(50, 50), MouseButton.Left);
window.MouseMove(At(70, 80));
var live = Get(window, "_inkPreview");
window.MouseMove(At(100, 100));
Check(live is not null && ReferenceEquals(live, Get(window, "_inkPreview")), "freehand preview appends without rebuilding the path");
window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.None);
window.KeyReleaseQwerty(PhysicalKey.V, RawInputModifiers.None);
Check(Get(window, "_capturedPointer") is null, "changing tools releases pointer capture");
window.MouseUp(At(100, 100), MouseButton.Left);
Check(window.History.Current.Annotations.Count == nmarks, "cancelled stroke is not committed");
var compare = window.GetVisualDescendants().OfType<Button>().First(b => b.Content is string text && text == "Before / after");
compare.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Check(((Canvas)Get(window, "_overlay")!).Children.Count == 0, "before view hides annotation handles");
compare.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
var selectedIds = (HashSet<string>)Get(window, "_selected")!;
selectedIds.Clear();
foreach (var a in window.History.Current.Annotations)
    selectedIds.Add(a.Id);
var originalOrder = window.History.Current.Annotations.Select(a => a.Id).ToArray();
Invoke(window, "Order", 10000);
Check(originalOrder.SequenceEqual(window.History.Current.Annotations.Select(a => a.Id)), "bring to front preserves selected object order");
Invoke(window, "Order", -10000);
Check(originalOrder.SequenceEqual(window.History.Current.Annotations.Select(a => a.Id)), "send to back preserves selected object order");
Invoke(window, "Group", true);
Check(window.History.Current.Annotations.Select(a => a.GroupId).Distinct().Count() == 1, "group selected objects");
var originalGroup = window.History.Current.Annotations[0].GroupId;
Invoke(window, "Duplicate");
var duplicated = window.History.Current.Annotations.Where(a => ((HashSet<string>)Get(window, "_selected")!).Contains(a.Id)).ToArray();
Check(duplicated.Select(a => a.GroupId).Distinct().Count() == 1 && duplicated[0].GroupId != originalGroup, "duplicate group gets an independent group identity");
Invoke(window, "DeleteSelected");
selectedIds.Clear();
foreach (var a in window.History.Current.Annotations)
    selectedIds.Add(a.Id);
Invoke(window, "Align", 0);
Check(window.History.Current.Annotations.Select(a => EditObjects.Bounds(a).X).Distinct().Count() == 1, "align selected objects left");
Invoke(window, "Group", false);
Check(window.History.Current.Annotations.All(a => a.GroupId is null), "ungroup objects");
var zoom = (Avalonia.Controls.NumericUpDown)Get(window, "_zoomNumber")!;
var before = window.History.Current;
zoom.Value = 200;
Check(ReferenceEquals(before, window.History.Current), "zoom does not change document pixels");
Invoke(window, "SetZoom", 0.5, new Point(400, 300));
var preferences = Path.Combine(platform.DataFolder, "Editor", "preferences.json");
Invoke(window, "SavePreferences");
Check(File.Exists(preferences), "tool preferences persist");
var autosave = (Task)window.GetType().GetMethod("Autosave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [])!;
for (var i = 0; i < 500 && !autosave.IsCompleted; i++)
{
    Dispatcher.UIThread.RunJobs();
    Thread.Sleep(5);
}

Check(autosave.IsCompleted, "recovery write finishes");
autosave.GetAwaiter().GetResult();
var recoveryFiles = Directory.GetFiles(Path.Combine(platform.DataFolder, "Editor"), "recovery*.dwedit");
Check(recoveryFiles.Length == 1, "dirty document autosaves for recovery");
var recovered = EditorDocuments.Load(recoveryFiles[0]);
Check(recovered.State.Annotations.Count == window.History.Current.Annotations.Count, "recovery retains all annotation objects");
var preset = new EditorPreset(800, 400, window.History.Current);
var presetCopy = EditorDocuments.ReadPreset(EditorDocuments.PresetJson(preset));
Check(presetCopy.State.Annotations.Count == preset.State.Annotations.Count, "preset round trip");
foreach (var invalidPreset in new[]
{
    "{\"Width\":800,\"Height\":400,\"State\":null}",
    "{\"Width\":30001,\"Height\":400,\"State\":{}}",
    "{\"Width\":30000,\"Height\":30000,\"State\":{}}",
    "{",
    EditorDocuments.PresetJson(preset).Replace("\"Opacity\":1", "\"Opacity\":2", StringComparison.Ordinal)
}

)
{
    var rejected = false;
    try
    {
        EditorDocuments.ReadPreset(invalidPreset);
    }
    catch (InvalidDataException)
    {
        rejected = true;
    }

    Check(rejected, "malformed preset is rejected without changing the document");
}

var scaled = (EditState)window.GetType().GetMethod("ScalePreset", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [preset, 400, 200])!;
Near(preset.State.Annotations[0].X1 / 2, scaled.Annotations[0].X1, "batch preset scales object coordinates");
Check(scaled.Annotations[0].Id != preset.State.Annotations[0].Id, "batch preset assigns independent object identities");
Check(EditorRenderer.TypefaceFor("Line one").GetGlyphs("Line one").All(g => g != 0), "Latin text resolves a font with visible glyphs");
Invoke(window, "SelectTool", EditTool.Ellipse);
Drag(400, 30, 480, 140, RawInputModifiers.Shift);
var circle = window.History.Current.Annotations.Last();
Near(circle.Bounds.Width, circle.Bounds.Height, "Shift draws a constrained circle");
Invoke(window, "Undo");
using (var large = new SKBitmap(3840, 2160))
{
    using (var c = new SKCanvas(large))
        c.Clear(SKColors.CadetBlue);
    var watch = System.Diagnostics.Stopwatch.StartNew();
    using var image = EditorRenderer.Render(large, EditState.Empty with { Adjustments = new(10, 10, 15) });
    Check(image.Width == 3840 && image.Height == 2160, "4K adjustment preserves dimensions");
    Console.WriteLine($"4K adjustment render: {watch.ElapsedMilliseconds} ms");
}

using (var frame = window.CaptureRenderedFrame())
{
    Check(frame is not null, "editor renders offscreen");
    frame!.Save(Path.Combine(root, "editor.png"));
}

Check(notices.All(n => n.StartsWith("Copied:", StringComparison.Ordinal)), "editing flows raise no errors: " + string.Join("; ", notices));
var previousGeneration = (int)Get(window, "_documentGeneration")!;
var previousState = window.History.Current;
Invoke(window, "LoadDocument", path);
Check(window.History.Current.Annotations.Count == 3, "open project replaces editor document");
var loadedState = window.History.Current;
var loadedPath = Get(window, "_projectPath");
var completeSave = window.GetType().GetMethod("CompleteSave", BindingFlags.Instance | BindingFlags.NonPublic)!;
var staleSaved = (bool)completeSave.Invoke(window, [previousState, previousGeneration, "stale.dwedit"])!;
Check(!staleSaved && ReferenceEquals(Get(window, "_saved"), loadedState) && Equals(Get(window, "_projectPath"), loadedPath), "late save cannot overwrite the next project's saved state or path");
var generation = (int)Get(window, "_documentGeneration")!;
Invoke(window, "Apply", loadedState.With(new Annotation(EditTool.Text, 10, 20, 10, 20, 0xFFFFFFFF, "newer edit")));
var recoveryPath = (string)window.GetType().GetProperty("RecoveryPath", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
EditorDocuments.Save(recoveryPath, new(1, "source.png", baseData, window.History.Current));
var savedSnapshot = (bool)completeSave.Invoke(window, [loadedState, generation, null])!;
Check(savedSnapshot && !ReferenceEquals(Get(window, "_saved"), window.History.Current) && File.Exists(recoveryPath), "saving an older snapshot preserves newer edits and their recovery");
Invoke(window, "LoadDocument", path);
window.Width = 760;
window.Height = 560;
Dispatcher.UIThread.RunJobs();
Check(((TabControl)Get(window, "_inspector")!).Bounds.Width > 250, "inspector remains available in a narrow window");
using (var frame = window.CaptureRenderedFrame())
    frame!.Save(Path.Combine(root, "editor-narrow.png"));
Invoke(window, "Apply", window.History.Current.With(new Annotation(EditTool.Rectangle, 20, 20, 50, 50, 0xFF00FF00)));
window.Close();
Dispatcher.UIThread.RunJobs();
Check(window.IsVisible && window.OwnedWindows.Count == 1, "unsaved close opens a confirmation dialog");
window.OwnedWindows.Single().Close("Cancel");
Dispatcher.UIThread.RunJobs();
Check(window.IsVisible, "Cancel keeps unsaved editor open");
window.Close();
Dispatcher.UIThread.RunJobs();
window.OwnedWindows.Single().Close("Save");
Dispatcher.UIThread.RunJobs();
Check(window.IsVisible && window.OwnedWindows.Count == 1, "Save opens export preview before writing");
window.OwnedWindows.Single().Close(false);
Dispatcher.UIThread.RunJobs();
Check(window.IsVisible, "cancelled export keeps unsaved work open");
window.Close();
Dispatcher.UIThread.RunJobs();
window.OwnedWindows.Single().Close("Discard");
Dispatcher.UIThread.RunJobs();
Check(!window.IsVisible, "Discard closes editor without saving");
Lang.Use("ar");
var arabic = new EditorWindow(Path.Combine(root, "arabic.png"), source.Copy(), new FakePlatform(), (_, _) =>
{
});
arabic.Show();
Dispatcher.UIThread.RunJobs();
Check(arabic.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft, "Arabic editor controls use RTL layout");
Check(((Canvas)Get(arabic, "_surface")!).FlowDirection == Avalonia.Media.FlowDirection.LeftToRight, "RTL never mirrors image coordinates");
using (var frame = arabic.CaptureRenderedFrame())
    frame!.Save(Path.Combine(root, "editor-arabic.png"));
arabic.Close();
Lang.Use("en");
Console.WriteLine($"All {count} editor checks passed. Evidence: {root}");
