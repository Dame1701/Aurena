// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using Timer = System.Threading.Timer;

namespace Aurena.Skins;

// Live reload is an authoring aid, off by default and never persisted. While on, this holds an inotify watch on
// the skins folder and, on any change, fires the supplied callback on the UI thread — debounced, because editors
// write a manifest in several bursts. Self-contained (FileSystemWatcher + Timer + dispatcher); the coordinator
// owns what "reload" actually does.
internal sealed class SkinFolderWatcher(IDispatcher dispatcher, Action onChanged, ILogger<SkinFolderWatcher> logger)
    : IDisposable
{
    // Editors write a manifest in several bursts; coalesce a run of file events into a single reload.
    private static readonly TimeSpan ReloadDebounce = TimeSpan.FromMilliseconds(250);

    private Timer? _reloadDebounce;
    private FileSystemWatcher? _watcher;

    public void Dispose()
    {
        Stop();
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    // Watches the skins folder so an author editing a manifest (or dropping in a new skin folder) sees the
    // change live. Every reload is debounced and re-dispatched onto the UI thread (Apply mutates Application
    // resources / the FontManager, which must run there).
    private void Start()
    {
        if (_watcher is not null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(AurenaPaths.SkinsDirectory);
            _reloadDebounce = new Timer(_ => dispatcher.Post(onChanged), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _watcher = new FileSystemWatcher(AurenaPaths.SkinsDirectory)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName
            };
            _watcher.Changed += OnSkinsFolderChanged;
            _watcher.Created += OnSkinsFolderChanged;
            _watcher.Deleted += OnSkinsFolderChanged;
            _watcher.Renamed += OnSkinsFolderChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to watch skins folder {Directory} for live reload", AurenaPaths.SkinsDirectory);
        }
    }

    private void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
        _reloadDebounce?.Dispose();
        _reloadDebounce = null;
    }

    private void OnSkinsFolderChanged(object sender, FileSystemEventArgs e) =>
        _reloadDebounce?.Change(ReloadDebounce, Timeout.InfiniteTimeSpan);
}