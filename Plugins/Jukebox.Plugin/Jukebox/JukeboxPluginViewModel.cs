// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.Jukebox;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ReactiveUI;

namespace Jukebox.Plugin.Jukebox;

public sealed class JukeboxPluginViewModel : MediaPluginViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IEnumerable<ITrackStore> _trackStores;
    private Bitmap? _artworkBitmap;

    public JukeboxPluginViewModel(
        IMemoryMessageBus messageBus,
        IDispatcher dispatcher,
        IEnumerable<ITrackStore> trackStores)
    {
        _dispatcher = dispatcher;
        _trackStores = trackStores;
        messageBus.SubscribeAsync<JukeboxQueueChangedEvent>(OnQueueChangedAsync).BindToApplicationLifetime();
    }

    public override IconDescriptor Icon => GeometryIcons.Jukebox;
    public override string FriendlyName => "Jukebox";
    public override string PluginName => "Jukebox";
    public override bool SupportsSearch => false;
    public override bool TriggersJukeboxMode => true;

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
        private set
        {
            var old = _artworkBitmap;
            this.RaiseAndSetIfChanged(ref _artworkBitmap, value);
            old?.Dispose();
        }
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
        _dispatcher.Post(() => UpdateFromState(e.State));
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
            foreach (var item in PendingQueue)
            {
                item.Artwork?.Dispose();
            }

            PendingQueue.Clear();
            HasPendingQueue = false;
            return;
        }

        var collection = ResolveCollection(state.NowPlaying.CollectionId);
        if (collection is null)
        {
            return;
        }

        CollectionName = collection.Name;
        Artist = collection.Artist;
        CurrentTrackName = state.NowPlaying.TrackTitle;
        ArtworkBitmap = LoadBitmap(collection.ArtworkPath);

        foreach (var item in PendingQueue)
        {
            item.Artwork?.Dispose();
        }

        PendingQueue.Clear();
        foreach (var entry in state.Queue)
        {
            var entryCollection = ResolveCollection(entry.CollectionId);
            PendingQueue.Add(new JukeboxQueueItemViewModel(entry, LoadBitmap(entryCollection?.ArtworkPath)));
        }

        HasPendingQueue = PendingQueue.Count > 0;
    }

    private TrackCollection? ResolveCollection(Guid collectionId)
    {
        foreach (var store in _trackStores)
        {
            var collection = store.GetItem(collectionId);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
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