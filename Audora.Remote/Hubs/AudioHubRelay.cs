// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Remote.Dtos;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;

namespace Audora.Remote.Hubs;

public sealed class AudioHubRelay : BackgroundService
{
    private readonly IHubContext<AudioHub> _hub;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IEnumerable<ITrackStore> _trackStores;

    public AudioHubRelay(IHubContext<AudioHub> hub, IMemoryMessageBus messageBus, IEnumerable<ITrackStore> trackStores)
    {
        _hub = hub;
        _messageBus = messageBus;
        _trackStores = trackStores;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _messageBus.SubscribeAsync<MediaPlayerStateChangedEvent>(OnStateChangedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaEngineTrackPositionChangedEvent>(OnPositionChangedAsync)
            .BindToApplicationLifetime();
        _messageBus.SubscribeAsync<VolumeChangedEvent>(OnVolumeChangedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaBrowserTrackCollectionChangedEvent>(OnCollectionBrowsedAsync)
            .BindToApplicationLifetime();
        _messageBus.SubscribeAsync<JukeboxQueueChangedEvent>(OnJukeboxQueueChangedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AppModeChangedEvent>(OnAppModeChangedAsync).BindToApplicationLifetime();

        return Task.CompletedTask;
    }

    private Task OnJukeboxQueueChangedAsync(JukeboxQueueChangedEvent e)
    {
        return _hub.Clients.All.SendAsync(HubEvents.JukeboxQueueChanged, e.State);
    }

    private Task OnAppModeChangedAsync(AppModeChangedEvent e)
    {
        return _hub.Clients.All.SendAsync(HubEvents.AppModeChanged,
            new { mode = e.Mode.ToString().ToLowerInvariant() });
    }

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
    {
        return _hub.Clients.All.SendAsync(HubEvents.PlaybackStateChanged, new { state = e.State.ToString() });
    }

    private Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        // Re-fetch from the store to get the latest object (ArtworkPath may have been updated
        // by AlbumUpdatedEvent after the event's collection reference was originally set).
        var collection = RefreshCollection(e.TrackCollection);
        var artworkUrl = $"/api/artwork/{collection.CollectionId}";

        var dto = new TrackChangedDto(
            new TrackCollectionDto(
                collection.CollectionId.ToString(),
                collection.Name,
                collection.Artist,
                collection.Year,
                artworkUrl,
                collection.OrderedTracks
                    .Select(t => new TrackDto(
                        t.Id.ToString(),
                        t.Name,
                        t.Index,
                        t.DiscNumber,
                        t.Duration.TotalSeconds))
                    .ToArray()),
            e.TrackIndex);

        return _hub.Clients.All.SendAsync(HubEvents.TrackChanged, dto);
    }

    private Task OnPositionChangedAsync(MediaEngineTrackPositionChangedEvent e)
    {
        return _hub.Clients.All.SendAsync(HubEvents.PositionChanged, new
        {
            position = e.Position,
            durationSeconds = e.Duration.TotalSeconds
        });
    }

    private Task OnVolumeChangedAsync(VolumeChangedEvent e)
    {
        return _hub.Clients.All.SendAsync(HubEvents.VolumeChanged,
            new VolumeStateDto((int)Math.Round(e.Volume * 100), e.IsMuted));
    }

    private Task OnCollectionBrowsedAsync(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is null)
        {
            return Task.CompletedTask;
        }

        var collection = RefreshCollection(e.TrackCollection);
        var artworkUrl = $"/api/artwork/{collection.CollectionId}";

        var dto = new TrackCollectionDto(
            collection.CollectionId.ToString(),
            collection.Name,
            collection.Artist,
            collection.Year,
            artworkUrl,
            collection.OrderedTracks
                .Select(t => new TrackDto(t.Id.ToString(), t.Name, t.Index, t.DiscNumber, t.Duration.TotalSeconds))
                .ToArray());

        return _hub.Clients.All.SendAsync(HubEvents.CollectionBrowsed, dto);
    }

    private TrackCollection RefreshCollection(TrackCollection collection)
    {
        foreach (var store in _trackStores)
        {
            var fresh = store.GetItem(collection.CollectionId);
            if (fresh is not null)
            {
                return fresh;
            }
        }

        return collection;
    }
}