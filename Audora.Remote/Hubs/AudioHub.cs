// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Models;
using Audora.Remote.Dtos;
using Microsoft.AspNetCore.SignalR;

namespace Audora.Remote.Hubs;

public class AudioHub : Hub
{
    private readonly IAudioPlayService _audioService;
    private readonly IEnumerable<IRemoteApiPlugin> _plugins;
    private readonly RemoteApiSettings _settings;
    private readonly IEnumerable<ITrackStore> _trackStores;

    public AudioHub(IAudioPlayService audioService, IEnumerable<ITrackStore> trackStores,
        IEnumerable<IRemoteApiPlugin> plugins, RemoteApiSettings settings)
    {
        _audioService = audioService;
        _trackStores = trackStores;
        _plugins = plugins;
        _settings = settings;
    }

    public override async Task OnConnectedAsync()
    {
        var stale = _audioService.PlayingTrackCollection;
        if (stale is not null)
        {
            var collection = Refresh(stale);
            var artworkUrl = $"/api/artwork/{collection.CollectionId}";

            var trackDto = new TrackChangedDto(
                new TrackCollectionDto(
                    collection.CollectionId.ToString(),
                    collection.Name,
                    collection.Artist,
                    collection.Year,
                    artworkUrl,
                    collection.OrderedTracks
                        .Select(t =>
                            new TrackDto(t.Id.ToString(), t.Name, t.Index, t.DiscNumber, t.Duration.TotalSeconds))
                        .ToArray()),
                _audioService.PlayingTrackIndex);

            await Clients.Caller.SendAsync("track-changed", trackDto);
        }

        await Clients.Caller.SendAsync("playback-state-changed", new { state = _audioService.State.ToString() });

        var volume = (int)Math.Round(_audioService.Volume * 100);
        await Clients.Caller.SendAsync("volume-changed", new VolumeStateDto(volume, _audioService.IsMuted));

        await Clients.Caller.SendAsync("app-mode-changed",
            new { mode = _settings.Mode.ToString().ToLowerInvariant() });

        foreach (var plugin in _plugins)
        {
            await plugin.OnClientConnectedAsync(Clients.Caller);
        }

        await base.OnConnectedAsync();
    }

    private TrackCollection Refresh(TrackCollection collection)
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