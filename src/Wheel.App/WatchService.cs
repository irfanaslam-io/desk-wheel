using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using Wheel.Core;
using Wheel.Core.Files;

namespace Wheel.App;

/// <summary>
/// Watched folders: each new file that fits a folder's rule is processed once it has finished arriving
/// (its size stops changing). Results go beside it, as with any other job. Wheel's own outputs are skipped,
/// so nothing loops.
/// </summary>
internal sealed class WatchService : IDisposable
{
    private readonly JobRunner _jobs;
    private readonly Func<Capabilities> _caps;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, WatchRule> _pending = new(StringComparer.Ordinal);
    private readonly HashSet<string> _madeByWheel = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, long> _lastSize = new(StringComparer.Ordinal);
    private readonly List<WatchRule> _absent = new(); // folders not there now (an unplugged disk): looked for again
    private int _ticks;
    private bool _busy;

    public WatchService(JobRunner jobs, Func<Capabilities> caps)
    {
        _jobs = jobs;
        _caps = caps;
        _jobs.OutputsWritten += outputs =>
        {
            lock (_madeByWheel)
            {
                if (_madeByWheel.Count > 2000) _madeByWheel.Clear(); // before adding, or the newest would loop
                foreach (var o in outputs) _madeByWheel.Add(o);
            }
        };
        _timer.Tick += (_, _) => _ = TickAsync();
    }

    /// <summary>Replaces the watched folders. Folders that aren't there yet are watched once they appear.</summary>
    public void Apply(IEnumerable<WatchRule> rules)
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        _pending.Clear();
        _absent.Clear();
        foreach (var rule in rules) Watch(rule);
        if (_watchers.Count + _absent.Count > 0) _timer.Start(); else _timer.Stop();
    }

    private void Watch(WatchRule rule)
    {
        if (!Directory.Exists(rule.Folder)) { _absent.Add(rule); return; }
        try
        {
            var watcher = new FileSystemWatcher(rule.Folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            var r = rule;
            var known = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal); // everything seen here so far
            foreach (var file in Directory.EnumerateFiles(rule.Folder)) known[file] = true;
            void Arrived(string path) { known[path] = true; _pending[path] = r; }
            watcher.Created += (_, e) => Arrived(e.FullPath);
            watcher.Renamed += (_, e) => Arrived(e.FullPath); // downloads often finish with a rename
            watcher.Error += (_, e) =>
            {
                // Too many files at once for the system to list: look for the ones it left out.
                Log.Write(e.GetException());
                try
                {
                    foreach (var file in Directory.EnumerateFiles(r.Folder)) if (!known.ContainsKey(file)) Arrived(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The folder is gone (a disk was unplugged): watch it again when it's back.
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!_watchers.Remove(watcher)) return;
                        watcher.Dispose();
                        _absent.Add(r);
                    });
                }
            };
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Log.Write(ex);
        }
    }

    private async Task TickAsync()
    {
        if (_busy) return; // the last batch is still converting
        _busy = true;
        try
        {
            if (++_ticks % 15 == 0 && _absent.Count > 0) // every 30 seconds
            {
                var looked = _absent.ToArray();
                var back = await Task.Run(() => looked.Where(r => Directory.Exists(r.Folder)).ToList()); // slow for network folders
                foreach (var rule in back) if (_absent.Remove(rule)) Watch(rule);
            }
            await ProcessReadyAsync();
        }
        catch (Exception ex) { Log.Write(ex); }
        finally { _busy = false; }
    }

    private async Task ProcessReadyAsync()
    {
        foreach (var (path, rule) in _pending.ToArray())
        {
            if (!File.Exists(path))
            {
                _pending.TryRemove(path, out _);
                _lastSize.Remove(path);
                continue;
            }
            // Still arriving? Wait until the size is the same on two checks in a row.
            long size;
            try { size = new FileInfo(path).Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            if (!_lastSize.TryGetValue(path, out var before) || before != size || size == 0)
            {
                _lastSize[path] = size;
                continue;
            }
            _pending.TryRemove(path, out _);
            _lastSize.Remove(path);

            var option = OptionRegistry.All.FirstOrDefault(o => o.Id == rule.OptionId);
            if (option is null) continue;
            bool mine;
            lock (_madeByWheel) mine = _madeByWheel.Contains(path);
            var made = mine ? new HashSet<string> { path } : new HashSet<string>();
            if (!WatchDecider.ShouldProcess(path, option, _caps(), made)) continue;
            Log.Trace($"Watched folder: {option.Id} for {path}");
            await _jobs.RunAsync(option, [path]);
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
