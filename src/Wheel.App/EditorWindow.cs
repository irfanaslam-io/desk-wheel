using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;
using Wheel.App.Platform;
using Wheel.Core;
using Wheel.Core.Editing;

namespace Wheel.App;

internal sealed partial class EditorWindow : Window
{
    private static readonly (EditTool Tool, string Label, Key Key)[] Tools = [(EditTool.Select, "Select", Key.V), (EditTool.Pen, "Pencil", Key.P), (EditTool.Brush, "Brush", Key.J), (EditTool.Line, "Line", Key.L), (EditTool.Arrow, "Arrow", Key.A), (EditTool.Rectangle, "Box", Key.R), (EditTool.Ellipse, "Ellipse", Key.O), (EditTool.Highlight, "Highlight", Key.H), (EditTool.Text, "Text", Key.T), (EditTool.Step, "Steps", Key.N), (EditTool.Callout, "Callout", Key.U), (EditTool.Blur, "Pixelate", Key.B), (EditTool.SoftBlur, "Soft blur", Key.K), (EditTool.Redact, "Redact", Key.X), (EditTool.Erase, "Eraser", Key.E), (EditTool.Crop, "Crop", Key.C), (EditTool.Eyedropper, "Eyedropper", Key.I)];
    private string _sourcePath;
    private SKBitmap _source;
    private readonly IPlatform _platform;
    private readonly Action<string, string> _notify;
    internal readonly EditHistory History = new();
    private EditState _saved = EditState.Empty;
    private readonly HashSet<string> _selected = new();
    private readonly Dictionary<EditTool, ToggleButton> _buttons = new();
    private readonly Canvas _surface = new()
    {
        Background = Ui.Stage,
        ClipToBounds = true,
        Focusable = true
    };
    private readonly Canvas _overlay = new()
    {
        IsHitTestVisible = false
    };
    private readonly Image _image = new()
    {
        Stretch = Stretch.Fill,
        IsHitTestVisible = false
    };
    private readonly TextBlock _status = new(), _title = new()
    {
        FontWeight = FontWeight.SemiBold,
        MaxWidth = 280,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly StackPanel _properties = new()
    {
        Spacing = 8,
        Margin = new Thickness(12)
    }, _objects = new()
    {
        Spacing = 6,
        Margin = new Thickness(10)
    };
    private readonly TabControl _inspector = new()
    {
        Width = 292
    };
    private SKBitmap? _rendered;
    private WriteableBitmap? _display;
    private EditTool _tool = EditTool.Select;
    private Annotation _style = new(EditTool.Pen, 0, 0, 0, 0, 0xFFE5383B, Size: 4)
    {
        FontSize = 28
    };
    private bool _closed;
    private bool _fit = true, _space, _compare, _snap, _grid, _rulers, _refreshing, _allowClose, _askingClose, _busy, _recoveryDirty;
    private double _scale = 1;
    private Vector _pan;
    private Point _origin;
    private Slider? _zoom;
    private NumericUpDown? _zoomNumber;
    private readonly DispatcherTimer _autosave = new()
    {
        Interval = TimeSpan.FromSeconds(15)
    };
    private readonly List<uint> _recent = new();
    private string? _projectPath;
    private string RecoveryPath => System.IO.Path.Combine(_platform.DataFolder, "Editor", "recovery-" + _sessionId + ".dwedit");
    private bool Dirty => !ReferenceEquals(History.Current, _saved);
    private EditState ViewState => _compare ? EditState.Empty : _tool == EditTool.Crop ? History.Current with
    {
        Crop = null
    }

    : History.Current;
    private EditorMap Map => new(_source.Width, _source.Height, ViewState);

    public EditorWindow(string sourcePath, SKBitmap source, IPlatform platform, Action<string, string> notify, EditState? initial = null, string? projectPath = null)
    {
        _sourcePath = sourcePath;
        _source = source;
        _platform = platform;
        _notify = notify;
        _projectPath = projectPath;
        History.Reset(initial ?? EditState.Empty);
        _saved = History.Current;
        LoadPreferences();
        Ui.Window(this, Tr("Image editor"));
        FlowDirection = Ui.Direction;
        _surface.FlowDirection = FlowDirection.LeftToRight;
        Width = 1200;
        Height = 800;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Screens.Primary is { } screen)
        {
            Width = Math.Min(Width, Math.Max(MinWidth, screen.WorkingArea.Width / screen.Scaling * 0.92));
            Height = Math.Min(Height, Math.Max(MinHeight, screen.WorkingArea.Height / screen.Scaling * 0.92));
        }

        var top = new WrapPanel
        {
            Margin = new Thickness(10),
            ItemSpacing = 6,
            LineSpacing = 6
        };
        top.Children.Add(_title);
        foreach (var (label, run) in new (string, Action)[]
        {
            ("Undo", Undo),
            ("Redo", Redo),
            ("Before / after", () =>
            {
                _compare = !_compare;
                Redraw();
            }),
            ("Open project", () => _ = OpenProject()),
            ("Save project", () => _ = SaveProject()),
            ("Recover", () => _ = Recover()),
            ("Copy", () => _ = Copy()),
            ("Export", () => _ = Export()),
            ("Done", () => _ = Finish()),
            ("Properties", () => _inspector.IsVisible = !_inspector.IsVisible)
        }

        )
            top.Children.Add(Button(label, run));
        var rail = new StackPanel
        {
            Spacing = 3,
            Margin = new Thickness(6)
        };
        foreach (var (tool, label, key) in Tools)
        {
            var b = new ToggleButton
            {
                Content = Tr(label),
                Padding = new Thickness(8, 6),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(b, Tr(label));
            ToolTip.SetTip(b, Tr(label) + " (" + key + ")");
            b.Click += (_, _) => SelectTool(tool);
            _buttons[tool] = b;
            rail.Children.Add(b);
        }

        _inspector.ItemsSource = new TabItem[]
        {
            new()
            {
                FontSize = 13,
                Padding = new Thickness(6),
                Header = Tr("Tool"),
                Content = new ScrollViewer
                {
                    Content = _properties
                }
            },
            new()
            {
                FontSize = 13,
                Padding = new Thickness(6),
                Header = Tr("Image"),
                Content = new ScrollViewer
                {
                    Content = ImageProperties()
                }
            },
            new()
            {
                FontSize = 13,
                Padding = new Thickness(6),
                Header = Tr("Beautify"),
                Content = new ScrollViewer
                {
                    Content = FrameProperties()
                }
            },
            new()
            {
                FontSize = 13,
                Padding = new Thickness(6),
                Header = Tr("Objects"),
                Content = new ScrollViewer
                {
                    Content = _objects
                }
            }
        };
        var body = new Grid
        {
            ColumnDefinitions = new("110,*,Auto")
        };
        body.Children.Add(new ScrollViewer { Content = rail, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Grid.SetColumn(_surface, 1);
        body.Children.Add(_surface);
        Grid.SetColumn(_inspector, 2);
        body.Children.Add(_inspector);
        _surface.Children.Add(_image);
        _surface.Children.Add(_overlay);
        var bottom = new DockPanel
        {
            Margin = new Thickness(10, 6)
        };
        var zoomControls = new WrapPanel
        {
            ItemSpacing = 8,
            LineSpacing = 4
        };
        zoomControls.Children.Add(Button("Fit", () =>
        {
            _fit = true;
            _pan = default;
            LayoutImage();
        }));
        zoomControls.Children.Add(Button("100%", () => SetZoom(1, new(_surface.Bounds.Width / 2, _surface.Bounds.Height / 2))));
        _zoom = new Slider
        {
            Minimum = 5,
            Maximum = 1600,
            Width = 120,
            Value = 100
        };
        AutomationProperties.SetName(_zoom, Tr("Zoom"));
        _zoom.ValueChanged += (_, _) =>
        {
            if (!_refreshing)
                SetZoom(_zoom.Value / 100, new(_surface.Bounds.Width / 2, _surface.Bounds.Height / 2));
        };
        zoomControls.Children.Add(_zoom);
        _zoomNumber = new NumericUpDown
        {
            Minimum = 5,
            Maximum = 1600,
            Value = 100,
            Increment = 10,
            Width = 124,
            FormatString = "0",
            FlowDirection = FlowDirection.LeftToRight
        };
        AutomationProperties.SetName(_zoomNumber, Tr("Zoom"));
        _zoomNumber.ValueChanged += (_, _) =>
        {
            if (!_refreshing && _zoomNumber.Value is { } n)
                SetZoom((double)n / 100, new(_surface.Bounds.Width / 2, _surface.Bounds.Height / 2));
        };
        zoomControls.Children.Add(_zoomNumber);
        zoomControls.Children.Add(Check("Snap", false, v => _snap = v));
        zoomControls.Children.Add(Check("Grid", false, v =>
        {
            _grid = v;
            DrawOverlay();
        }));
        zoomControls.Children.Add(Check("Rulers", false, v =>
        {
            _rulers = v;
            DrawOverlay();
        }));
        _status.FontSize = 11;
        _status.FlowDirection = FlowDirection.LeftToRight;
        DockPanel.SetDock(_status, Dock.Bottom);
        bottom.Children.Add(_status);
        bottom.Children.Add(zoomControls);
        var root = new DockPanel
        {
            Background = Ui.Canvas
        };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(body);
        Content = root;
        _surface.SizeChanged += (_, _) => LayoutImage();
        _surface.PointerPressed += OnPressed;
        _surface.PointerMoved += OnMoved;
        _surface.PointerReleased += OnReleased;
        _surface.PointerCaptureLost += (_, _) => CancelGesture();
        _surface.PointerWheelChanged += (_, e) =>
        {
            SetZoom(_scale * Math.Pow(1.15, e.Delta.Y), e.GetPosition(_surface));
            e.Handled = true;
        };
        DragDrop.SetAllowDrop(_surface, true);
        _surface.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        });
        _surface.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var f = e.Data.GetFiles()?.Select(x => x.TryGetLocalPath()).OfType<string>().FirstOrDefault();
            if (f is not null)
                _ = InsertImage(f);
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        });
        KeyDown += OnKey;
        KeyUp += (_, e) =>
        {
            if (e.Key == Key.Space)
                _space = false;
        };
        Deactivated += (_, _) =>
        {
            _space = false;
            CancelGesture();
        };
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _closed = true;
            _documentGeneration++;
            CancelGesture();
            _propertyTimer.Stop();
            _lifetime.Cancel();
            _autosave.Stop();
            _display?.Dispose();
            _rendered?.Dispose();
            _source.Dispose();
        };
        _autosave.Tick += async (_, _) => await Autosave();
        _autosave.Start();
        SelectTool(EditTool.Select);
        Redraw();
        Opened += (_, _) => _surface.Focus();
    }

    private Button Button(string label, Action action)
    {
        var b = new Button
        {
            Content = Tr(label),
            Padding = new Thickness(8, 6)
        };
        AutomationProperties.SetName(b, Tr(label));
        b.Click += (_, _) =>
        {
            FlushPending();
            action();
        };
        if (label == "Save project")
            ToolTip.SetTip(b, Tr("Editable projects include the original image; export a flattened image to share redacted pictures."));
        return b;
    }

    private CheckBox Check(string label, bool value, Action<bool> change)
    {
        var c = new CheckBox
        {
            Content = Tr(label),
            IsChecked = value,
            MinHeight = 26
        };
        c.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                FlushPending();
                change(c.IsChecked == true);
            }
        };
        return c;
    }

    private void SelectTool(EditTool tool)
    {
        FlushPending();
        CommitTyping();
        CancelGesture();
        if (tool != EditTool.Select)
            _selected.Clear();
        _tool = tool;
        if (tool == EditTool.Callout)
            _style = _style with
            {
                FillArgb = _style.FillArgb ?? 0xFFFFFFFF
            };
        if (tool == EditTool.Step)
            _style = _style with
            {
                Number = 0
            };
        _compare = false;
        foreach (var (t, b) in _buttons)
            b.IsChecked = t == tool;
        _surface.Cursor = new Cursor(tool == EditTool.Select ? StandardCursorType.Arrow : StandardCursorType.Cross);
        RebuildProperties();
        Redraw();
    }

    private void Apply(EditState state)
    {
        if (_closed)
            return;
        try
        {
            _ = new EditorMap(_source.Width, _source.Height, state);
            History.Apply(state);
            _recoveryDirty = true;
            _compare = false;
            Redraw();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
        {
            Error(ex);
        }
    }

    private void Undo()
    {
        FlushPending();
        CancelTyping();
        CancelGesture();
        if (History.Undo())
        {
            _selected.Clear();
            _recoveryDirty = true;
            RefreshInspector();
            Redraw();
        }
    }

    private void Redo()
    {
        FlushPending();
        CancelTyping();
        CancelGesture();
        if (History.Redo())
        {
            _selected.Clear();
            _recoveryDirty = true;
            RefreshInspector();
            Redraw();
        }
    }

    private void Error(Exception ex)
    {
        Log.Write(ex);
        _notify(Tr("Couldn't edit"), ex.Message);
    }

    private void Redraw()
    {
        if (_closed)
            return;
        try
        {
            var next = EditorRenderer.Render(_source, ViewState);
            var display = ToAvalonia(next);
            _image.Source = display;
            _display?.Dispose();
            _rendered?.Dispose();
            _display = display;
            _rendered = next;
            _selected.RemoveWhere(id => !History.Current.Annotations.Any(a => a.Id == id));
            _title.Text = System.IO.Path.GetFileName(_sourcePath) + (Dirty ? " •" : "");
            _refreshing = true;
            foreach (var sync in _bindings)
                sync();
            _refreshing = false;
            RebuildObjects();
            LayoutImage();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or FormatException or InvalidOperationException)
        {
            Error(ex);
        }
    }

    private void LayoutImage()
    {
        if (_closed || _rendered is null)
            return;
        if (_fit)
            _scale = Math.Min(1, Math.Max(0.01, Math.Min((_surface.Bounds.Width - 40) / _rendered.Width, (_surface.Bounds.Height - 40) / _rendered.Height)));
        _origin = new((_surface.Bounds.Width - _rendered.Width * _scale) / 2 + _pan.X, (_surface.Bounds.Height - _rendered.Height * _scale) / 2 + _pan.Y);
        _image.Width = _rendered.Width * _scale;
        _image.Height = _rendered.Height * _scale;
        Canvas.SetLeft(_image, _origin.X);
        Canvas.SetTop(_image, _origin.Y);
        _refreshing = true;
        if (_zoom is not null)
            _zoom.Value = _scale * 100;
        if (_zoomNumber is not null)
            _zoomNumber.Value = (decimal)(_scale * 100);
        _refreshing = false;
        _title.Text = System.IO.Path.GetFileName(_sourcePath) + (Dirty ? " •" : "");
        _status.Text = $"{_rendered.Width} × {_rendered.Height} px · {_scale * 100:0}% · " + Tr("Space: pan") + (Dirty ? " · " + Tr("Unsaved changes") : "");
        DrawOverlay();
    }

    private void SetZoom(double zoom, Point at)
    {
        if (_closed || _rendered is null)
            return;
        var x = (at.X - _origin.X) / _scale;
        var y = (at.Y - _origin.Y) / _scale;
        _fit = false;
        _scale = Math.Clamp(zoom, 0.05, 16);
        _pan = new(at.X - x * _scale - (_surface.Bounds.Width - _rendered.Width * _scale) / 2, at.Y - y * _scale - (_surface.Bounds.Height - _rendered.Height * _scale) / 2);
        LayoutImage();
    }

    private (double X, double Y) ToImage(Point p) => Map.Inverse((p.X - _origin.X) / _scale, (p.Y - _origin.Y) / _scale);
    private Point ToView(double x, double y)
    {
        var p = Map.Forward(x, y);
        return new(_origin.X + p.X * _scale, _origin.Y + p.Y * _scale);
    }
}
