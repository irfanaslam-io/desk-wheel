using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Wheel.App.Platform;
using Wheel.Core;
using Wheel.Core.Capture;

#pragma warning disable CS0067
sealed class FakePlatform : IPlatform
{
    public bool Space { get; set; }
    public bool Mouse { get; set; } = true;
    public PixelPoint Cursor { get; set; }
    public string FileManagerName => "Files";
    public string[] KeyLegend => ["Shift", "Ctrl", "Alt"];
    public string DataFolder { get; } = Path.Combine(Path.GetTempPath(), "desk-wheel-editor-profile-" + Guid.NewGuid().ToString("N"));
    public string HotkeyName => "Alt+Space";

    public event Action<WheelMode>? WheelKeyTapped;
    public event Action? EscapePressed;
    public event Action? HotkeyPressed;
    public event Action<CaptureKind>? CaptureHotkeyPressed;
    public event Action? ClipboardHotkeyPressed;
    public bool CaptureWindowShadow { get; set; }
    public bool StartAtLogin { get; set; }

    public bool IsSpaceDown() => Space;
    public bool IsPrimaryButtonDown() => Mouse;
    public PixelPoint CursorPixel(Screens screens) => Cursor;
    public WheelMode? ModeForKey(Key key) => null;
    public Task<(string[]? Files, string? Problem)> GetSelectedFilesAsync() => Task.FromResult<(string[]?, string?)>(([], null));
    public void BringToFront()
    {
    }

    public string CaptureShortcut(CaptureKind kind) => "";
    public Task<(bool Ok, string? Problem)> CaptureAsync(CaptureKind kind, string outputPng) => throw new NotImplementedException();
    public int ScreenNumberUnderPointer() => 0;
    public Task CopyImageAsync(string pngPath)
    {
        Copied = File.ReadAllBytes(pngPath);
        return Task.CompletedTask;
    }

    public void OpenFolder(string folder)
    {
    }

    public void OpenFile(string path)
    {
    }

    public void OpenInBrowser(string path)
    {
    }

    public bool RegisterHotkey(out string? problem)
    {
        problem = null;
        return true;
    }

    public bool StartListening(out string? problem)
    {
        problem = null;
        return true;
    }

    public string DescribeInput() => "";
    public bool ForegroundIsFileManager() => true;
    public void CopyText(string text)
    {
    }

    public void CopyFiles(IReadOnlyList<string> paths)
    {
    }

    public long ClipboardChangeCount() => 0;
    public Wheel.Core.Clipboard.ClipboardContent? Content { get; set; }
    public byte[]? Copied { get; private set; }

    public Wheel.Core.Clipboard.ClipboardContent? ReadClipboard() => Content;
    public void Reveal(string path)
    {
    }

    public void OpenTerminal(string path)
    {
    }

    public Task<(IReadOnlyList<string> Moved, string? Problem)> MoveToTrashAsync(IReadOnlyList<string> paths) => throw new NotImplementedException();
    public void Dispose()
    {
    }
}
