using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Wheel.Core.Disk;
using Wheel.Core.Packs;

namespace Wheel.App;

/// <summary>
/// Asks once before an optional part of Desk Wheel is downloaded (the background remover), shows the download,
/// and says whether it's ready. Nothing is downloaded without a click.
/// </summary>
internal sealed class PackDownloadWindow : Window
{
    private readonly PackInfo _pack;
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 6, IsVisible = false };
    private readonly TextBlock _status = Ui.Caption("");
    private readonly Button _download;
    private readonly TaskCompletionSource<bool> _done = new();
    private CancellationTokenSource? _cts;

    private PackDownloadWindow(PackInfo pack, string title, string explanation, IconKind icon)
    {
        _pack = pack;
        Ui.Window(this, title);
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var file = pack.ForThisComputer;
        _download = Ui.Primary(file is null ? Tr("Not available here") : Trf($"Download ({DiskScanner.FormatSize(file.Size)})"), () => _ = DownloadAsync(), IconKind.Save);
        _download.IsEnabled = file is not null;
        var cancel = Ui.Ghost(Tr("Not now"), Close);

        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { Ui.Icon(icon, 28, Ui.Accent), Ui.Title(title) },
        };
        Content = new StackPanel
        {
            Margin = new Thickness(22, 20), Spacing = 12,
            Children =
            {
                heading,
                Ui.Body(explanation),
                _progress,
                _status,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, _download },
                },
            },
        };
        Closed += (_, _) =>
        {
            _cts?.Cancel();
            _done.TrySetResult(MediaEngine.Packs.IsInstalled(_pack));
        };
    }

    /// <summary>True once the pack is installed (already, or downloaded now); false if they chose not to.</summary>
    public static Task<bool> EnsureAsync(PackInfo pack, string title, string explanation, IconKind icon)
    {
        if (MediaEngine.Packs.IsInstalled(pack)) return Task.FromResult(true);
        var window = new PackDownloadWindow(pack, title, explanation, icon);
        window.Show();
        window.Activate();
        return window._done.Task;
    }

    private async Task DownloadAsync()
    {
        _cts = new CancellationTokenSource();
        _download.IsEnabled = false;
        _progress.IsVisible = true;
        _status.Text = Tr("Connecting…");
        _status.Foreground = Ui.Muted;
        var progress = new Progress<PackProgress>(p =>
        {
            _progress.Value = p.Total > 0 ? (double)p.Done / p.Total : 0;
            _status.Text = p.Unpacking ? Tr("Unpacking…") : Trf($"{DiskScanner.FormatSize(p.Done)} of {DiskScanner.FormatSize(p.Total)}");
        });
        try
        {
            await MediaEngine.Packs.InstallAsync(_pack, progress, _cts.Token);
            Log.Trace($"{_pack.Name} downloaded.");
            Close();
        }
        catch (OperationCanceledException)
        {
            _status.Text = Tr("Download stopped.");
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Net.Http.HttpRequestException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write(ex);
            _status.Text = ex is System.Net.Http.HttpRequestException
                ? Tr("Couldn't reach GitHub. Check the internet connection and try again.")
                : ex.Message;
            _status.Foreground = Ui.DangerText;
            _download.Content = Tr("Try again");
            _download.IsEnabled = true;
            _progress.IsVisible = false;
        }
    }
}
