using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wheel.Core.Editing;
using PixelRect = Wheel.Core.Editing.PixelRect;

namespace Wheel.App;

internal sealed partial class EditorWindow
{
    private TextBox? _text;
    private readonly List<Action> _bindings = new();
    private readonly DispatcherTimer _propertyTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(180)
    };
    private Action? _pendingProperty;
    private void Queue(Action action)
    {
        _pendingProperty = action;
        _propertyTimer.Stop();
        _propertyTimer.Tick -= PropertyTick;
        _propertyTimer.Tick += PropertyTick;
        _propertyTimer.Start();
    }

    private void PropertyTick(object? s, EventArgs e) => FlushPending();
    private void FlushPending()
    {
        _propertyTimer.Stop();
        var action = _pendingProperty;
        _pendingProperty = null;
        action?.Invoke();
    }

    private static string Hex(uint color) => "#" + color.ToString("X8", CultureInfo.InvariantCulture);
    private static bool ParseColor(string? text, out uint color)
    {
        if (Color.TryParse(text, out var c))
        {
            color = c.ToUInt32();
            return true;
        }

        color = 0;
        return false;
    }

    private void Remember(uint c)
    {
        _recent.Remove(c);
        _recent.Insert(0, c);
        if (_recent.Count > 8)
            _recent.RemoveAt(8);
    }

    private void StyleChange(Func<Annotation, Annotation> change)
    {
        _style = change(_style);
        SavePreferences();
        if (Selected.Any())
            Apply(History.Current with { Annotations = History.Current.Annotations.Select(a => _selected.Contains(a.Id) && !a.Locked ? change(a) : a).ToArray() });
    }

    private TextBlock Heading(string text) => new()
    {
        Text = Tr(text),
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 8, 0, 2),
        Foreground = Ui.Text
    };
    private NumericUpDown Number(StackPanel panel, string label, double value, double min, double max, Action<double>? change = null)
    {
        var row = new DockPanel();
        var n = new NumericUpDown
        {
            Value = (decimal)value,
            Minimum = (decimal)min,
            Maximum = (decimal)max,
            Increment = 1,
            Width = 104,
            FormatString = "0.##",
            FlowDirection = FlowDirection.LeftToRight
        };
        DockPanel.SetDock(n, Dock.Right);
        row.Children.Add(n);
        row.Children.Add(new TextBlock { Text = Tr(label), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(row);
        Avalonia.Automation.AutomationProperties.SetName(n, Tr(label));
        if (change is not null)
            n.ValueChanged += (_, _) =>
            {
                if (!_refreshing && n.Value is { } v)
                {
                    FlushPending();
                    change((double)v);
                }
            };
        return n;
    }

    private void Slider(StackPanel panel, string label, double value, double min, double max, Action<double> change)
    {
        var caption = new TextBlock
        {
            Text = Tr(label) + $" · {value:0.##}"
        };
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value
        };
        Avalonia.Automation.AutomationProperties.SetName(slider, Tr(label));
        panel.Children.Add(caption);
        panel.Children.Add(slider);
        slider.ValueChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var v = slider.Value;
            caption.Text = Tr(label) + $" · {v:0.##}";
            Queue(() => change(v));
        };
    }

    private ComboBox Choice(StackPanel panel, string label, string[] values, int index, Action<int> changed)
    {
        panel.Children.Add(new TextBlock { Text = Tr(label) });
        var box = new ComboBox
        {
            ItemsSource = values.Select(Tr).ToArray(),
            SelectedIndex = index,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        panel.Children.Add(box);
        box.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && box.SelectedIndex >= 0)
                changed(box.SelectedIndex);
        };
        return box;
    }

    private void ColorField(StackPanel panel, string label, uint value, Action<uint> change)
    {
        panel.Children.Add(new TextBlock { Text = Tr(label) });
        var row = new DockPanel();
        var input = new TextBox
        {
            Text = Hex(value),
            Watermark = "#RRGGBB / #AARRGGBB",
            MinWidth = 112,
            FlowDirection = FlowDirection.LeftToRight
        };
        Avalonia.Automation.AutomationProperties.SetName(input, Tr(label));
        var apply = Button("Apply", () =>
        {
            if (ParseColor(input.Text, out var c))
            {
                Remember(c);
                change(c);
            }
            else
                _notify(Tr("Invalid color"), Tr("Use a HEX color such as #E8622C."));
        });
        DockPanel.SetDock(apply, Dock.Right);
        row.Children.Add(apply);
        row.Children.Add(input);
        panel.Children.Add(row);
    }

    private void RebuildProperties()
    {
        _refreshing = true;
        _properties.Children.Clear();
        var selected = Selected.FirstOrDefault();
        if (selected is not null)
            _style = selected;
        _properties.Children.Add(Heading(selected is null ? Tools.First(t => t.Tool == _tool).Label : "Selection"));
        var context = selected?.Tool ?? _tool;
        if (context is not (EditTool.Crop or EditTool.Redact or EditTool.Blur or EditTool.SoftBlur or EditTool.Image))
        {
            var colors = new WrapPanel
            {
                ItemSpacing = 5,
                LineSpacing = 5
            };
            foreach (var color in new uint[]
            {
                0xFFE5383B,
                0xFFE8622C,
                0xFFF6C90E,
                0xFF2BB673,
                0xFF3D8BFD,
                0xFFFFFFFF,
                0xFF111111
            }.Concat(_recent).Distinct())
            {
                var b = new Button
                {
                    Width = 24,
                    Height = 24,
                    Background = new SolidColorBrush(color),
                    Padding = default
                };
                ToolTip.SetTip(b, Hex(color));
                b.Click += (_, _) =>
                {
                    Remember(color);
                    StyleChange(a => a with { ColorArgb = color });
                    RebuildProperties();
                };
                colors.Children.Add(b);
            }

            _properties.Children.Add(colors);
            ColorField(_properties, "Color", _style.ColorArgb, c => StyleChange(a => a with { ColorArgb = c }));
            var rgb = new StackPanel
            {
                Spacing = 4
            };
            uint current = _style.ColorArgb;
            foreach (var (channel, shift) in new[]
            {
                ("Red", 16),
                ("Green", 8),
                ("Blue", 0)
            }

            )
                Number(rgb, channel, (current >> shift) & 255, 0, 255, v => StyleChange(a => a with { ColorArgb = (a.ColorArgb & ~(255u << shift)) | ((uint)v << shift) }));
            _properties.Children.Add(new Expander { Header = Tr("RGB color"), Content = rgb });
        }

        if (context is not (EditTool.Crop or EditTool.Text or EditTool.Redact or EditTool.Blur or EditTool.SoftBlur or EditTool.Image))
        {
            Slider(_properties, "Thickness", _style.Size, 1, 100, v => StyleChange(a => a with { Size = v }));
            Number(_properties, "Pixels", _style.Size, 1, 2000, v => StyleChange(a => a with { Size = v }));
        }

        if (context is not (EditTool.Crop or EditTool.Redact or EditTool.Blur or EditTool.SoftBlur))
            Slider(_properties, "Opacity", _style.Opacity * 100, 0, 100, v => StyleChange(a => a with { Opacity = v / 100 }));
        if (context is EditTool.Rectangle or EditTool.Ellipse or EditTool.Callout)
        {
            _properties.Children.Add(Check("Outline", _style.Outline, v => StyleChange(a => a with { Outline = v })));
            _properties.Children.Add(Check("Fill shape", _style.FillArgb is not null, v =>
            {
                StyleChange(a => a with { FillArgb = v ? _style.ColorArgb : null });
                RebuildProperties();
            }));
            if (_style.FillArgb is { } fill)
                ColorField(_properties, "Fill color", fill, c => StyleChange(a => a with { FillArgb = c }));
        }

        if (context is EditTool.Rectangle or EditTool.Ellipse or EditTool.Line or EditTool.Arrow)
            _properties.Children.Add(Check("Dashed", _style.Dashed, v => StyleChange(a => a with { Dashed = v })));
        if (context == EditTool.Arrow)
            Choice(_properties, "Arrowhead", ["Filled", "Open", "Both ends"], Array.IndexOf(new[] { "end", "open", "both" }, _style.ArrowStyle), i => StyleChange(a => a with { ArrowStyle = new[] { "end", "open", "both" }[i] }));
        if (context == EditTool.Step)
            Number(_properties, "Number", _style.Number > 0 ? _style.Number : History.Current.NextStepNumber, 1, 9999, v => StyleChange(a => a with { Number = (int)v }));
        if (_tool is EditTool.Pen or EditTool.Brush or EditTool.Erase)
            _properties.Children.Add(Check("Pen pressure", _pressureEnabled, v =>
            {
                _pressureEnabled = v;
                SavePreferences();
            }));
        if (_tool == EditTool.Erase)
            _properties.Children.Add(Check("Erase image pixels", _pixelEraser, v =>
            {
                _pixelEraser = v;
                SavePreferences();
            }));
        if (_tool is EditTool.Blur or EditTool.SoftBlur || selected?.Tool is EditTool.Blur or EditTool.SoftBlur)
            Slider(_properties, "Strength", _style.Strength, 2, 100, v => StyleChange(a => a with { Strength = v }));
        if (_tool is EditTool.Text or EditTool.Callout || selected?.Tool is EditTool.Text or EditTool.Callout)
        {
            _properties.Children.Add(Heading("Text"));
            _text = new TextBox
            {
                Text = selected?.Text ?? _style.Text ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 90
            };
            _properties.Children.Add(_text);
            Number(_properties, "Font size", _style.FontSize, 6, 4000, v => StyleChange(a => a with { FontSize = v }));
            var font = new TextBox
            {
                Text = _style.FontFamily,
                Watermark = Tr("Font family")
            };
            _properties.Children.Add(font);
            _properties.Children.Add(Button("Apply font", () => StyleChange(a => a with { FontFamily = font.Text ?? "sans-serif" })));
            _properties.Children.Add(Check("Bold", _style.Bold, v => StyleChange(a => a with { Bold = v })));
            Choice(_properties, "Alignment", ["Left", "Center", "Right"], Array.IndexOf(new[] { "left", "center", "right" }, _style.Alignment), i => StyleChange(a => a with { Alignment = new[] { "left", "center", "right" }[i] }));
            _properties.Children.Add(Check("Text background", _style.TextBackground is not null, v =>
            {
                StyleChange(a => a with { TextBackground = v ? 0xFFFFFFFF : null });
                RebuildProperties();
            }));
            if (_style.TextBackground is { } bg)
                ColorField(_properties, "Background color", bg, c => StyleChange(a => a with { TextBackground = c }));
            _properties.Children.Add(Button("Apply text", () =>
            {
                var text = _text.Text ?? "";
                StyleChange(a => a with { Text = text });
            }));
        }

        if (_tool == EditTool.Crop)
        {
            _properties.Children.Add(Heading("Crop"));
            var ratios = new[]
            {
                0d,
                (double)_source.Width / _source.Height,
                1,
                4d / 3,
                3d / 2,
                16d / 9
            };
            Choice(_properties, "Aspect ratio", ["Free", "Original", "1:1", "4:3", "3:2", "16:9"], 0, i => _cropRatio = ratios[i]);
            var custom = new TextBox
            {
                Watermark = "16:9"
            };
            _properties.Children.Add(custom);
            _properties.Children.Add(Button("Set ratio", () =>
            {
                var p = (custom.Text ?? "").Split(':');
                if (p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && a > 0 && b > 0 && double.IsFinite(a / b))
                    _cropRatio = a / b;
            }));
            var crop = History.Current.Crop ?? new(0, 0, _source.Width, _source.Height);
            var x = Number(_properties, "X", crop.X, 0, _source.Width);
            var y = Number(_properties, "Y", crop.Y, 0, _source.Height);
            var w = Number(_properties, "Width", crop.Width, 1, _source.Width);
            var h = Number(_properties, "Height", crop.Height, 1, _source.Height);
            _properties.Children.Add(Button("Apply crop", () => Apply(History.Current with { Crop = new PixelRect((double)x.Value!, (double)y.Value!, (double)w.Value!, (double)h.Value!).ClampTo(_source.Width, _source.Height) })));
            _properties.Children.Add(Button("Reset crop", () => Apply(History.Current with { Crop = null })));
        }

        if (_selected.Count > 0)
        {
            _properties.Children.Add(Heading("Selection"));
            foreach (var (label, action) in new (string, Action)[]
            {
                ("Duplicate", Duplicate),
                ("Delete", DeleteSelected),
                ("Bring forward", () => Order(1)),
                ("Send backward", () => Order(-1)),
                ("Bring to front", () => Order(10000)),
                ("Send to back", () => Order(-10000)),
                ("Group", () => Group(true)),
                ("Ungroup", () => Group(false))
            }

            )
                _properties.Children.Add(Button(label, action));
            Choice(_properties, "Align", ["Left", "Center", "Right", "Top", "Middle", "Bottom", "Distribute horizontally", "Distribute vertically"], -1, Align);
        }

        _refreshing = false;
    }

    private StackPanel ImageProperties()
    {
        var p = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(12)
        };
        p.Children.Add(Heading("Image"));
        var size = new EditorMap(_source.Width, _source.Height, History.Current);
        var w = Number(p, "Width", size.ContentWidth, 1, 30000);
        var h = Number(p, "Height", size.ContentHeight, 1, 30000);
        var locked = true;
        var setting = false;
        w.ValueChanged += (_, _) =>
        {
            if (!_refreshing && locked && !setting && w.Value is { } v)
            {
                setting = true;
                var m = new EditorMap(_source.Width, _source.Height, History.Current);
                h.Value = v * (decimal)(m.ContentHeight / m.ContentWidth);
                setting = false;
            }
        };
        h.ValueChanged += (_, _) =>
        {
            if (!_refreshing && locked && !setting && h.Value is { } v)
            {
                setting = true;
                var m = new EditorMap(_source.Width, _source.Height, History.Current);
                w.Value = v * (decimal)(m.ContentWidth / m.ContentHeight);
                setting = false;
            }
        };
        _bindings.Add(() =>
        {
            var m = new EditorMap(_source.Width, _source.Height, History.Current);
            w.Value = (decimal)m.ContentWidth;
            h.Value = (decimal)m.ContentHeight;
        });
        p.Children.Add(Check("Lock aspect ratio", true, v => locked = v));
        p.Children.Add(Button("Resize", () => Apply(History.Current with { OutputWidth = (int)w.Value!, OutputHeight = (int)h.Value! })));
        var percent = Number(p, "Percent", 50, 1, 1000);
        p.Children.Add(Button("Resize by percent", () =>
        {
            var map = new EditorMap(_source.Width, _source.Height, History.Current);
            Apply(History.Current with { OutputWidth = Math.Max(1, (int)(map.ContentWidth * (double)percent.Value! / 100)), OutputHeight = Math.Max(1, (int)(map.ContentHeight * (double)percent.Value! / 100)) });
        }));
        p.Children.Add(Button("Original size", () => Apply(History.Current with { OutputWidth = null, OutputHeight = null })));
        p.Children.Add(Button("Rotate 90°", () => Apply(History.Current with { Rotation = (History.Current.Rotation + 90) % 360, OutputWidth = null, OutputHeight = null })));
        p.Children.Add(Button("Flip horizontal", () => Apply(History.Current with { FlipX = !History.Current.FlipX })));
        p.Children.Add(Button("Flip vertical", () => Apply(History.Current with { FlipY = !History.Current.FlipY })));
        Number(p, "Straighten", History.Current.Rotation, -360, 360, v => Apply(History.Current with { Rotation = v }));
        foreach (var (label, min, max, get, set) in new (string, double, double, Func<ImageAdjustments, double>, Func<ImageAdjustments, double, ImageAdjustments>)[]
        {
            ("Brightness", -100, 100, a => a.Brightness, (a, v) => a with { Brightness = v }),
            ("Contrast", -100, 100, a => a.Contrast, (a, v) => a with { Contrast = v }),
            ("Saturation", -100, 100, a => a.Saturation, (a, v) => a with { Saturation = v }),
            ("Exposure", -3, 3, a => a.Exposure, (a, v) => a with { Exposure = v }),
            ("Temperature", -100, 100, a => a.Temperature, (a, v) => a with { Temperature = v })
        }

        )
            Slider(p, label, get(History.Current.Adjustments), min, max, v => Apply(History.Current with { Adjustments = set(History.Current.Adjustments, v) }));
        p.Children.Add(Check("Grayscale", false, v => Apply(History.Current with { Adjustments = History.Current.Adjustments with { Grayscale = v } })));
        p.Children.Add(Button("Reset adjustments", () => Apply(History.Current with { Adjustments = new() })));
        p.Children.Add(Button("Insert image", () => _ = PickOverlay()));
        p.Children.Add(Button("Paste image", () => _ = PasteImage()));
        p.Children.Add(Button("Watermark", () => _ = AddWatermark()));
        p.Children.Add(Button("Remove background", () => _ = RemoveBackground()));
        p.Children.Add(Heading("Presets"));
        p.Children.Add(Button("Save preset", () => _ = SavePreset()));
        p.Children.Add(Button("Apply preset", () => _ = LoadPreset()));
        p.Children.Add(Button("Batch preset", () => _ = BatchPreset()));
        return p;
    }

    private StackPanel FrameProperties()
    {
        var p = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(12)
        };
        p.Children.Add(Heading("Beautify"));
        FrameStyle Current() => History.Current.Frame ?? Frames.Presets[0];
        var existing = History.Current.Frame;
        var layout = Frames.Layout(_source.Width, _source.Height, existing);
        Choice(p, "Background", new[] { "Off" }.Concat(Frames.Presets.Select(f => f.Name)).ToArray(), existing is null ? 0 : Array.FindIndex(Frames.Presets, f => f.Name == existing.Name) + 1, i => Apply(History.Current with { Frame = i == 0 ? null : Frames.Presets[i - 1] }));
        ColorField(p, "Gradient start", Current().FromArgb, c => Apply(History.Current with { Frame = Current() with { FromArgb = c } }));
        ColorField(p, "Gradient end", Current().ToArgb, c => Apply(History.Current with { Frame = Current() with { ToArgb = c } }));
        ColorField(p, "Solid background", 0xFFFFFFFF, c => Apply(History.Current with { Frame = Current() with { FromArgb = c, ToArgb = c } }));
        Number(p, "Padding", layout.Padding, 0, 1000, v => Apply(History.Current with { Frame = Current() with { Padding = v } }));
        Number(p, "Corner radius", layout.Radius, 0, 500, v => Apply(History.Current with { Frame = Current() with { Radius = v } }));
        Number(p, "Shadow", layout.Shadow, 0, 100, v => Apply(History.Current with { Frame = Current() with { Shadow = v } }));
        Choice(p, "Output aspect", ["Automatic", "1:1", "4:3", "16:9", "9:16"], 0, i => Apply(History.Current with { Frame = Current() with { AspectRatio = i == 0 ? null : new[] { 0d, 1, 4d / 3, 16d / 9, 9d / 16 }[i] } }));
        return p;
    }

    private void RebuildObjects()
    {
        _objects.Children.Clear();
        foreach (var a in History.Current.Annotations.Reverse())
        {
            var row = new WrapPanel
            {
                ItemSpacing = 4,
                LineSpacing = 4
            };
            var label = Tr(Tools.FirstOrDefault(t => t.Tool == a.Tool).Label ?? "Image") + (string.IsNullOrEmpty(a.Text) ? "" : " · " + a.Text[..Math.Min(a.Text.Length, 16)]);
            var b = Button((_selected.Contains(a.Id) ? "● " : "") + label, () =>
            {
                FlushPending();
                if (a.Locked)
                    return;
                if (!(_selected.Contains(a.Id)))
                    _selected.Add(a.Id);
                else
                    _selected.Remove(a.Id);
                RebuildProperties();
                RebuildObjects();
                DrawOverlay();
            });
            row.Children.Add(b);
            row.Children.Add(Check("Show", !a.Hidden, v => Apply(History.Current.Update(a with { Hidden = !v }))));
            row.Children.Add(Check("Lock", a.Locked, v => Apply(History.Current.Update(a with { Locked = v }))));
            _objects.Children.Add(row);
        }
    }

    private void DeleteSelected()
    {
        Apply(History.Current.Remove(_selected));
        _selected.Clear();
        RebuildProperties();
    }

    private void Duplicate()
    {
        var groups = new Dictionary<string, string>();
        string? CopyGroup(string? id)
        {
            if (id is null)
                return null;
            if (!groups.TryGetValue(id, out var copy))
                groups[id] = copy = Guid.NewGuid().ToString("N");
            return copy;
        }

        var copies = Selected.Select(a => EditObjects.Move(a, 16, 16) with { Id = Guid.NewGuid().ToString("N"), GroupId = CopyGroup(a.GroupId) }).ToArray();
        _selected.Clear();
        foreach (var a in copies)
            _selected.Add(a.Id);
        Apply(History.Current with { Annotations = History.Current.Annotations.Concat(copies).ToArray() });
    }

    private void MoveSelected(double dx, double dy) => Apply(History.Current with { Annotations = History.Current.Annotations.Select(a => _selected.Contains(a.Id) && !a.Locked ? EditObjects.Move(a, dx, dy) : a).ToArray() });
    private void Group(bool group)
    {
        var id = group ? Guid.NewGuid().ToString("N") : null;
        Apply(History.Current with { Annotations = History.Current.Annotations.Select(a => _selected.Contains(a.Id) && !a.Locked ? a with { GroupId = id } : a).ToArray() });
    }

    private void Order(int amount)
    {
        var list = History.Current.Annotations.ToList();
        var chosen = Selected.ToArray();
        if (Math.Abs(amount) >= list.Count)
        {
            var ids = chosen.Select(a => a.Id).ToHashSet();
            var rest = list.Where(a => !ids.Contains(a.Id));
            Apply(History.Current with { Annotations = amount > 0 ? rest.Concat(chosen).ToArray() : chosen.Concat(rest).ToArray() });
            return;
        }

        if (amount > 0)
            Array.Reverse(chosen);
        foreach (var a in chosen)
        {
            var i = list.IndexOf(a);
            list.RemoveAt(i);
            list.Insert(Math.Clamp(i + amount, 0, list.Count), a);
        }

        Apply(History.Current with { Annotations = list.ToArray() });
    }

    private void Align(int mode)
    {
        var items = Selected.ToArray();
        if (items.Length < 2)
            return;
        var all = EditObjects.Union(items);
        var moves = new Dictionary<string, (double X, double Y)>();
        if (mode >= 6)
        {
            var horizontal = mode == 6;
            var sorted = items.OrderBy(a => horizontal ? EditObjects.Bounds(a).X : EditObjects.Bounds(a).Y).ToArray();
            if (sorted.Length < 3)
                return;
            var free = (horizontal ? all.Width : all.Height) - sorted.Sum(a => horizontal ? EditObjects.Bounds(a).Width : EditObjects.Bounds(a).Height);
            var cursor = horizontal ? all.X : all.Y;
            foreach (var a in sorted)
            {
                var b = EditObjects.Bounds(a);
                moves[a.Id] = horizontal ? (cursor - b.X, 0) : (0, cursor - b.Y);
                cursor += (horizontal ? b.Width : b.Height) + free / (sorted.Length - 1);
            }
        }
        else
            foreach (var a in items)
            {
                var b = EditObjects.Bounds(a);
                moves[a.Id] = mode switch
                {
                    0 => (all.X - b.X, 0),
                    1 => (all.X + all.Width / 2 - b.X - b.Width / 2, 0),
                    2 => (all.Right - b.Right, 0),
                    3 => (0, all.Y - b.Y),
                    4 => (0, all.Y + all.Height / 2 - b.Y - b.Height / 2),
                    _ => (0, all.Bottom - b.Bottom)
                };
            }

        Apply(History.Current with { Annotations = History.Current.Annotations.Select(a => moves.TryGetValue(a.Id, out var m) ? EditObjects.Move(a, m.X, m.Y) : a).ToArray() });
    }
}
