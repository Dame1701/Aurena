// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Shell;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Jukebox.Plugin.Events;
using ReactiveUI;

namespace Jukebox.Plugin.Jukebox;

internal sealed class JukeboxPluginViewModel : MediaPluginViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus _messageBus;
    private Bitmap? _artworkBitmap;
    private bool _hasQueueNext;

    public JukeboxPluginViewModel(
        IMemoryMessageBus messageBus,
        IDispatcher dispatcher,
        IJukeboxService jukeboxService)
    {
        _messageBus = messageBus;
        _dispatcher = dispatcher;
        ClearQueueCommand = ReactiveCommand.Create(jukeboxService.ClearQueue);
        messageBus.SubscribeAsync<JukeboxQueueChangedEvent>(OnQueueChangedAsync);
    }

    public ICommand ClearQueueCommand { get; }

    public override IconDescriptor Icon => GeometryIcons.Jukebox;
    public override string FriendlyName => "Jukebox";
    public override string PluginName => "Jukebox";
    public override bool SupportsSearch => false;
    public override ShellMode? ShellMode => new JukeboxShellMode(_hasQueueNext);

    public string? CollectionName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? Artist
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public Bitmap? ArtworkBitmap
    {
        get => _artworkBitmap;
        private set => this.RaiseAndSetIfChanged(ref _artworkBitmap, value);
    }

    public string? CurrentTrackName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<JukeboxQueueItemViewModel> PendingQueue { get; } = [];

    public bool IsQueueEmpty
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool HasPendingQueue
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    private Task OnQueueChangedAsync(JukeboxQueueChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
            UpdateFromState(e.State);

            // The transport's Next button is gated on whether a next queue item exists. When that changes
            // while this tab is the active shell, re-publish our shell mode so the transport updates — this
            // keeps the kernel free of any queue-specific subscription.
            var hasQueueNext = e.State.Queue.Length > 0;
            if (hasQueueNext != _hasQueueNext)
            {
                _hasQueueNext = hasQueueNext;
                if (IsSelected)
                {
                    _messageBus.Publish(new ShellModeChangedEvent(ShellMode));
                }
            }
        });
        return Task.CompletedTask;
    }

    private void UpdateFromState(JukeboxState state)
    {
        IsQueueEmpty = state.NowPlaying is null && state.Queue.Length == 0;

        if (state.NowPlaying is null)
        {
            CollectionName = null;
            Artist = null;
            CurrentTrackName = null;
            ArtworkBitmap = null;
            PendingQueue.Clear();
            HasPendingQueue = false;
            return;
        }

        // Render entirely from the entry's own snapshot (title/artist/collection name/artwork), captured
        // at add-time, so the queue never needs to resolve the live collection — which a source without a
        // resident summary (retro's GetItem is a no-op) couldn't supply anyway.
        var nowPlaying = state.NowPlaying;
        CollectionName = nowPlaying.CollectionName;
        Artist = nowPlaying.Artist;
        CurrentTrackName = nowPlaying.TrackTitle;
        ArtworkBitmap = LoadBitmap(nowPlaying.ArtworkPath);

        PendingQueue.ReplaceWith(state.Queue.Select(entry =>
            new JukeboxQueueItemViewModel(entry, LoadBitmap(entry.ArtworkPath))));

        HasPendingQueue = PendingQueue.Count > 0;
    }

    private static Bitmap? LoadBitmap(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return new Bitmap(path);
        }
        catch
        {
            return null;
        }
    }
}