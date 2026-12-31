using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Wheel.Core.Editing;
using PixelRect = Wheel.Core.Editing.PixelRect;

namespace Wheel.App;

internal sealed partial class EditorWindow
{
    private Point? _start;
    private (double X, double Y) _from;
    private Vector _panStart;
    private string _gesture = "";
    private EditState? _gestureState;
    private PixelRect _selectionBounds;
    private PixelRect? _previewBounds;
    private int _corner;
    private readonly List<(double X, double Y)> _points = new();
    private readonly List<double> _pressures = new();
    private bool _pressureEnabled, _pixelEraser;
    private double _cropRatio;
    private TextBox? _typing;
    private IPointer? _capturedPointer;
    private Polyline? _inkPreview;
    private void Capture(IPointer pointer)
    {
        _capturedPointer = pointer;
        pointer.Capture(_surface);
    }

    private Annotation? _typingObject;
    private IEnumerable<Annotation> Selected => History.Current.Annotations.Where(a => _selected.Contains(a.Id) && !a.Locked && !a.Hidden);

    private (double X, double Y) Clamp((double X, double Y) p) => (Math.Clamp(p.X, 0, _source.Width), Math.Clamp(p.Y, 0, _source.Height));
    private (double X, double Y) Snap((double X, double Y) p)
    {
        if (!_snap)
            return p;
        var xs = History.Current.Annotations.Where(a => !_selected.Contains(a.Id) && !a.Hidden).SelectMany(a => new[] { a.Bounds.X, a.Bounds.Right, (a.Bounds.X + a.Bounds.Right) / 2 }).Concat(new[] { 0d, _source.Width / 2d, (double)_source.Width });
        var ys = History.Current.Annotations.Where(a => !_selected.Contains(a.Id) && !a.Hidden).SelectMany(a => new[] { a.Bounds.Y, a.Bounds.Bottom, (a.Bounds.Y + a.Bounds.Bottom) / 2 }).Concat(new[] { 0d, _source.Height / 2d, (double)_source.Height });
        var x = xs.OrderBy(v => Math.Abs(v - p.X)).First();
        var y = ys.OrderBy(v => Math.Abs(v - p.Y)).First();
        var tolerance = 6 / _scale;
        return (Math.Abs(x - p.X) < tolerance ? x : p.X, Math.Abs(y - p.Y) < tolerance ? y : p.Y);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_busy || _compare)
            return;
        FlushPending();
        if (_typing is not null && new Rect(_typing.Bounds.Size).Contains(e.GetPosition(_typing)))
            return;
        var props = e.GetCurrentPoint(_surface).Properties;
        if (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed)
            return;
        CommitTyping();
        _surface.Focus();
        var at = e.GetPosition(_surface);
        _from = Snap(Clamp(ToImage(at)));
        _start = at;
        _gestureState = History.Current;
        _panStart = _pan;
        _previewBounds = null;
        if (_space || props.IsMiddleButtonPressed)
        {
            _gesture = "pan";
            Capture(e.Pointer);
            return;
        }

        if (_tool == EditTool.Eyedropper)
        {
            var x = (int)((at.X - _origin.X) / _scale);
            var y = (int)((at.Y - _origin.Y) / _scale);
            if (_rendered is not null && x >= 0 && y >= 0 && x < _rendered.Width && y < _rendered.Height)
            {
                _style = _style with
                {
                    ColorArgb = (uint)_rendered.GetPixel(x, y)
                };
                Remember(_style.ColorArgb);
                RebuildProperties();
            }

            CancelGesture();
            return;
        }

        if (_tool == EditTool.Select)
        {
            var selected = Selected.ToArray();
            _selectionBounds = EditObjects.Union(selected);
            var corners = Corners(_selectionBounds);
            _corner = Array.FindIndex(corners, p => Math.Sqrt(Math.Pow(p.X - at.X, 2) + Math.Pow(p.Y - at.Y, 2)) < 9);
            if (selected.Length > 0 && _corner >= 0)
            {
                _gesture = "resize";
                Capture(e.Pointer);
                return;
            }

            var hit = History.Current.Annotations.Reverse().FirstOrDefault(a => EditObjects.Hit(a, _from.X, _from.Y, 6 / _scale));
            if (hit is null)
            {
                if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                    _selected.Clear();
                _gesture = "marquee";
            }
            else
            {
                if (e.ClickCount == 2 && hit.Tool is EditTool.Text or EditTool.Callout)
                {
                    _selected.Clear();
                    _selected.Add(hit.Id);
                    BeginTyping(at, hit);
                    CancelGesture();
                    return;
                }

                if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift) && !_selected.Contains(hit.Id))
                    _selected.Clear();
                var group = hit.GroupId is null ? new[]
                {
                    hit
                }

                : History.Current.Annotations.Where(a => a.GroupId == hit.GroupId && !a.Locked && !a.Hidden);
                foreach (var a in group)
                    _selected.Add(a.Id);
                _selectionBounds = EditObjects.Union(Selected);
                _gesture = "move";
            }

            RebuildProperties();
            RebuildObjects();
            DrawOverlay();
            Capture(e.Pointer);
            return;
        }

        if (_tool == EditTool.Text)
        {
            BeginTyping(at);
            CancelGesture();
            return;
        }

        if (_tool == EditTool.Step)
        {
            Apply(History.Current.With(NewMark(_from, _from) with { Number = _style.Number > 0 ? _style.Number : History.Current.NextStepNumber }));
            _style = _style with
            {
                Number = 0
            };
            CancelGesture();
            return;
        }

        if (_tool == EditTool.Erase && !_pixelEraser)
        {
            var hit = History.Current.Annotations.Reverse().FirstOrDefault(a => EditObjects.Hit(a, _from.X, _from.Y, 8 / _scale));
            if (hit is not null)
                Apply(History.Current.Remove(new HashSet<string> { hit.Id }));
            CancelGesture();
            return;
        }

        _gesture = "draw";
        if (_tool == EditTool.Crop && History.Current.Crop is { } crop)
        {
            var corners = Corners(crop);
            _corner = Array.FindIndex(corners, p => Math.Sqrt(Math.Pow(p.X - at.X, 2) + Math.Pow(p.Y - at.Y, 2)) < 9);
            if (_corner >= 0)
            {
                _selectionBounds = crop;
                _gesture = "crop-resize";
            }
        }

        _points.Clear();
        _pressures.Clear();
        _points.Add(_from);
        _pressures.Add(Pressure(e));
        Capture(e.Pointer);
    }

    private double Pressure(PointerEventArgs e) => e.Pointer.Type == PointerType.Pen ? Math.Clamp(e.GetCurrentPoint(_surface).Properties.Pressure, 0.05, 1) : 1;
    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_start is not { } start)
            return;
        var at = e.GetPosition(_surface);
        var p = Snap(Clamp(ToImage(at)));
        if (_gesture == "pan")
        {
            _pan = _panStart + (at - start);
            LayoutImage();
            return;
        }

        if (_gesture is "move" or "resize" or "crop-resize")
        {
            _previewBounds = _gesture == "move" ? new(_selectionBounds.X + p.X - _from.X, _selectionBounds.Y + p.Y - _from.Y, _selectionBounds.Width, _selectionBounds.Height) : ResizeBounds(p, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            DrawOverlay();
            return;
        }

        if (_tool is EditTool.Pen or EditTool.Brush or EditTool.Erase && _gesture == "draw")
        {
            if (_points.Count < 200000 && Math.Abs(p.X - _points[^1].X) + Math.Abs(p.Y - _points[^1].Y) > 0.3 / _scale)
            {
                _points.Add(p);
                _pressures.Add(Pressure(e));
                if (_inkPreview is null)
                    DrawOverlay();
                else
                    _inkPreview.Points.Add(ToView(p.X, p.Y));
            }

            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            p = EditObjects.Constrain(_from.X, _from.Y, p.X, p.Y, _tool is EditTool.Rectangle or EditTool.Ellipse or EditTool.Crop);
        _previewBounds = RectFor(p);
        DrawOverlay();
    }

    private PixelRect RectFor((double X, double Y) p)
    {
        if (_tool == EditTool.Crop && _cropRatio > 0)
        {
            var w = Math.Abs(p.X - _from.X);
            var h = Math.Abs(p.Y - _from.Y);
            if (w / Math.Max(h, 0.01) > _cropRatio)
                w = h * _cropRatio;
            else
                h = w / _cropRatio;
            p = (_from.X + Math.CopySign(w, p.X - _from.X), _from.Y + Math.CopySign(h, p.Y - _from.Y));
        }

        return PixelRect.FromCorners(_from.X, _from.Y, p.X, p.Y);
    }

    private PixelRect ResizeBounds((double X, double Y) p, bool aspect)
    {
        var b = _selectionBounds;
        var ax = _corner is 0 or 3 ? b.Right : b.X;
        var ay = _corner is 0 or 1 ? b.Bottom : b.Y;
        var w = Math.Max(1, Math.Abs(p.X - ax));
        var h = Math.Max(1, Math.Abs(p.Y - ay));
        var ratio = _gesture == "crop-resize" && _cropRatio > 0 ? _cropRatio : aspect ? b.Width / Math.Max(1, b.Height) : 0;
        if (ratio > 0)
        {
            if (w / h > ratio)
                h = w / ratio;
            else
                w = h * ratio;
        }

        return new(_corner is 0 or 3 ? ax - w : ax, _corner is 0 or 1 ? ay - h : ay, w, h);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_start is null)
            return;
        var state = _gestureState ?? History.Current;
        var p = Snap(Clamp(ToImage(e.GetPosition(_surface))));
        var gesture = _gesture;
        var preview = _previewBounds;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && gesture == "draw")
            p = EditObjects.Constrain(_from.X, _from.Y, p.X, p.Y, _tool is EditTool.Rectangle or EditTool.Ellipse or EditTool.Crop);
        _start = null;
        _gesture = "";
        if (gesture == "move" || gesture == "resize")
        {
            var target = preview ?? _selectionBounds;
            var sx = gesture == "resize" ? target.Width / Math.Max(1, _selectionBounds.Width) : 1;
            var sy = gesture == "resize" ? target.Height / Math.Max(1, _selectionBounds.Height) : 1;
            var dx = target.X - _selectionBounds.X * sx;
            var dy = target.Y - _selectionBounds.Y * sy;
            if (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(sx - 1) + Math.Abs(sy - 1) > 0.001)
                Apply(state with { Annotations = state.Annotations.Select(a => _selected.Contains(a.Id) && !a.Locked ? EditObjects.Transform(a, sx, sy, dx, dy) : a).ToArray() });
        }
        else if (gesture == "crop-resize" && preview is { } resized)
            Apply(state with { Crop = resized.ClampTo(_source.Width, _source.Height) });
        else if (gesture == "marquee")
        {
            var b = RectFor(p);
            foreach (var a in state.Annotations.Where(a => !a.Hidden && !a.Locked))
            {
                var r = EditObjects.Bounds(a);
                if (r.X >= b.X && r.Y >= b.Y && r.Right <= b.Right && r.Bottom <= b.Bottom)
                    _selected.Add(a.Id);
            }

            RebuildProperties();
            RebuildObjects();
        }
        else if (gesture == "draw")
        {
            if (_tool is EditTool.Pen or EditTool.Brush or EditTool.Erase)
            {
                var mark = Annotation.Freehand(_points, _style.ColorArgb, _style.Size);
                mark = Style(mark) with
                {
                    Tool = _tool,
                    Pressures = _pressureEnabled ? _pressures.ToArray() : null
                };
                Apply(state.With(mark));
            }
            else
            {
                var b = RectFor(p);
                if (b.Width >= EditGeometry.MinimumSize || b.Height >= EditGeometry.MinimumSize)
                {
                    if (_tool == EditTool.Crop)
                    {
                        if (b.Width >= 1 && b.Height >= 1)
                            Apply(state with { Crop = b.ClampTo(_source.Width, _source.Height) });
                    }
                    else
                    {
                        var mark = NewMark(_from, p);
                        if (_tool == EditTool.Callout)
                            mark = mark with
                            {
                                Text = _text?.Text ?? "",
                                FillArgb = _style.FillArgb
                            };
                        Apply(state.With(mark));
                    }
                }
            }
        }

        _capturedPointer = null;
        e.Pointer.Capture(null);
        _previewBounds = null;
        _points.Clear();
        _pressures.Clear();
        DrawOverlay();
    }

    private Annotation Style(Annotation a) => a with
    {
        ColorArgb = _style.ColorArgb,
        Size = _style.Size,
        Opacity = _style.Opacity,
        FillArgb = _style.FillArgb,
        Outline = _style.Outline,
        Dashed = _style.Dashed,
        ArrowStyle = _style.ArrowStyle,
        FontSize = _style.FontSize,
        FontFamily = _style.FontFamily,
        Bold = _style.Bold,
        Alignment = _style.Alignment,
        TextBackground = _style.TextBackground,
        Strength = _style.Strength
    };
    private Annotation NewMark((double X, double Y) a, (double X, double Y) b) => Style(new(_tool, a.X, a.Y, b.X, b.Y, _style.ColorArgb, Text: _tool is EditTool.Text or EditTool.Callout ? _style.Text : null));
    private void CancelGesture()
    {
        var pointer = _capturedPointer;
        _capturedPointer = null;
        _start = null;
        _gesture = "";
        _previewBounds = null;
        _points.Clear();
        _pressures.Clear();
        _inkPreview = null;
        if (pointer?.Captured == _surface)
            pointer.Capture(null);
        DrawOverlay();
    }

    private Point[] Corners(PixelRect b) => [ToView(b.X, b.Y), ToView(b.Right, b.Y), ToView(b.Right, b.Bottom), ToView(b.X, b.Bottom)];
    private void DrawOverlay()
    {
        _overlay.Children.Clear();
        _inkPreview = null;
        if (_closed || _compare || _rendered is null)
            return;
        void Line(Point a, Point b, IBrush color, double thickness = 1)
        {
            _overlay.Children.Add(new Line { StartPoint = a, EndPoint = b, Stroke = color, StrokeThickness = thickness });
        }

        if (_grid && _scale >= 8)
        {
            for (var x = Math.Max(0, (int)(-_origin.X / _scale)); x <= _rendered.Width && _origin.X + x * _scale < _surface.Bounds.Width; x++)
                Line(new(_origin.X + x * _scale, Math.Max(0, _origin.Y)), new(_origin.X + x * _scale, Math.Min(_surface.Bounds.Height, _origin.Y + _image.Height)), Ui.Line);
            for (var y = Math.Max(0, (int)(-_origin.Y / _scale)); y <= _rendered.Height && _origin.Y + y * _scale < _surface.Bounds.Height; y++)
                Line(new(Math.Max(0, _origin.X), _origin.Y + y * _scale), new(Math.Min(_surface.Bounds.Width, _origin.X + _image.Width), _origin.Y + y * _scale), Ui.Line);
        }

        if (_rulers)
        {
            for (var x = 0; x < _surface.Bounds.Width; x += 50)
            {
                var t = new TextBlock
                {
                    Text = $"{(x - _origin.X) / _scale:0}",
                    FontSize = 10,
                    Foreground = Ui.Muted
                };
                Canvas.SetLeft(t, x);
                _overlay.Children.Add(t);
            }

            for (var y = 30; y < _surface.Bounds.Height; y += 50)
            {
                var t = new TextBlock
                {
                    Text = $"{(y - _origin.Y) / _scale:0}",
                    FontSize = 10,
                    Foreground = Ui.Muted
                };
                Canvas.SetTop(t, y);
                _overlay.Children.Add(t);
            }
        }

        if (_points.Count > 0 && _gesture == "draw" && _tool is EditTool.Pen or EditTool.Brush or EditTool.Erase)
        {
            var path = new Polyline
            {
                Stroke = _tool == EditTool.Erase ? Brushes.Gray : new SolidColorBrush(_style.ColorArgb),
                StrokeThickness = Math.Max(1, _style.Size * _scale),
                StrokeLineCap = PenLineCap.Round,
                Opacity = _style.Opacity
            };
            foreach (var p in _points)
                path.Points.Add(ToView(p.X, p.Y));
            _inkPreview = path;
            _overlay.Children.Add(path);
        }

        PixelRect? bounds = _previewBounds ?? (_tool == EditTool.Crop ? History.Current.Crop : _tool == EditTool.Select && Selected.Any() ? EditObjects.Union(Selected) : null);
        if (bounds is not { } box)
            return;
        var corners = Corners(box);
        var poly = new Polygon
        {
            Points = new Avalonia.Collections.AvaloniaList<Point>(corners),
            Stroke = Ui.Accent,
            StrokeThickness = 1.5,
            Fill = Brushes.Transparent
        };
        _overlay.Children.Add(poly);
        foreach (var point in corners)
        {
            var h = new Rectangle
            {
                Width = 8,
                Height = 8,
                Fill = Ui.Surface,
                Stroke = Ui.Accent,
                StrokeThickness = 1
            };
            Canvas.SetLeft(h, point.X - 4);
            Canvas.SetTop(h, point.Y - 4);
            _overlay.Children.Add(h);
        }

        if (_tool == EditTool.Crop)
        {
            for (var i = 1; i < 3; i++)
            {
                var t = i / 3d;
                Line(ToView(box.X + box.Width * t, box.Y), ToView(box.X + box.Width * t, box.Bottom), Brushes.White);
                Line(ToView(box.X, box.Y + box.Height * t), ToView(box.Right, box.Y + box.Height * t), Brushes.White);
            }

            var full = new Rect(_origin, new Size(_image.Width, _image.Height));
            var cutout = new StreamGeometry();
            using (var context = cutout.Open())
            {
                context.BeginFigure(corners[0], true);
                foreach (var point in corners.Skip(1))
                    context.LineTo(point);
                context.EndFigure(true);
            }

            _overlay.Children.Insert(0, new Avalonia.Controls.Shapes.Path { Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), cutout), Fill = new SolidColorBrush(0x77000000) });
        }
    }

    private void BeginTyping(Point at, Annotation? existing = null)
    {
        _typingObject = existing ?? NewMark(ToImage(at), ToImage(at));
        _typing = new TextBox
        {
            Text = existing?.Text ?? _style.Text ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            MaxLength = 100000,
            Width = 240,
            MinHeight = 90,
            Watermark = Tr("Text · Ctrl+Enter to apply"),
            FontSize = 16
        };
        Canvas.SetLeft(_typing, at.X);
        Canvas.SetTop(_typing, at.Y);
        _surface.Children.Add(_typing);
        _typing.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
            {
                CommitTyping();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelTyping();
                e.Handled = true;
            }
        };
        _typing.Focus();
    }

    private void CommitTyping()
    {
        if (_typing is null || _typingObject is null)
            return;
        var text = _typing.Text;
        var a = _typingObject with
        {
            Text = text
        };
        CancelTyping();
        if (!string.IsNullOrWhiteSpace(text))
        {
            Apply(History.Current.Annotations.Any(x => x.Id == a.Id) ? History.Current.Update(a) : History.Current.With(a));
            _selected.Clear();
            _selected.Add(a.Id);
            RebuildProperties();
        }
    }

    private void CancelTyping()
    {
        if (_typing is not null)
            _surface.Children.Remove(_typing);
        _typing = null;
        _typingObject = null;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox || _typing is not null)
            return;
        FlushPending();
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (command && e.Key == Key.Z)
        {
            if (shift)
                Redo();
            else
                Undo();
        }
        else if (command && e.Key == Key.Y)
            Redo();
        else if (command && e.Key == Key.S)
        {
            if (shift)
                _ = SaveProject();
            else
                _ = Export();
        }
        else if (command && e.Key == Key.C)
            _ = Copy();
        else if (command && e.Key == Key.V)
            _ = PasteImage();
        else if (command && e.Key == Key.A)
        {
            _selected.Clear();
            foreach (var a in History.Current.Annotations.Where(a => !a.Locked && !a.Hidden))
                _selected.Add(a.Id);
            DrawOverlay();
        }
        else if (command && e.Key == Key.D)
            Duplicate();
        else if (command && e.Key == Key.G)
            Group(!shift);
        else if (e.Key == Key.Delete || e.Key == Key.Back)
            DeleteSelected();
        else if (e.Key == Key.Space && !command)
        {
            _space = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelGesture();
            _selected.Clear();
            _compare = false;
            Redraw();
        }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var n = shift ? 10 : 1;
            MoveSelected(e.Key == Key.Left ? -n : e.Key == Key.Right ? n : 0, e.Key == Key.Up ? -n : e.Key == Key.Down ? n : 0);
        }
        else if (!command && Tools.FirstOrDefault(t => t.Key == e.Key) is { Label: not null } tool)
            SelectTool(tool.Tool);
        else
            return;
        e.Handled = true;
    }
}
