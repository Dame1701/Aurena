// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Models;
using Aurena.Core.Remote;
using Aurena.Remote;
using Aurena.Remote.Sse;
using RemoteWeb.Plugin.Dtos;

namespace RemoteWeb.Plugin.Sse;

/// <summary>
///     Tracks live SSE connections, fans broadcasts out to every connection, and pushes the
///     current-state snapshot to a newly connected client (the work the old SignalR hub did on
///     <c>OnConnectedAsync</c>).
/// </summary>
internal sealed class SseConnectionManager : IRemoteBroadcaster
{
    private readonly IAccentColorResolver _accentResolver;
    private readonly IAudioPlayService _audioService;
    private readonly ConcurrentDictionary<Guid, Channel<SseMessage>> _connections = new();
    private readonly IEnumerable<IRemoteApiPlugin> _plugins;
    private readonly RemoteWebShellState _shellState;
    private readonly IEnumerable<ITrackStore> _trackStores;

    public SseConnectionManager(IAudioPlayService audioService, IEnumerable<ITrackStore> trackStores,
        IEnumerable<IRemoteApiPlugin> plugins, RemoteWebShellState shellState, IAccentColorResolver accentResolver)
    {
        _audioService = audioService;
        _trackStores = trackStores;
        _plugins = plugins;
        _shellState = shellState;
        _accentResolver = accentResolver;
    }

    internal SseConnection Register()
    {
        // Bounded + drop-oldest so a slow client throttling on high-frequency position-changed
        // events sheds stale frames instead of ballooning memory.
        var channel = Channel.CreateBounded<SseMessage>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        var id = Guid.NewGuid();
        _connections[id] = channel;
        return new SseConnection(id, channel.Reader, new ChannelEventSink(channel.Writer));
    }

    public void Unregister(Guid id)
    {
        if (_connections.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public Task BroadcastAsync(string eventName, string json)
    {
        var message = new SseMessage(eventName, json);
        foreach (var channel in _connections.Values)
        {
            channel.Writer.TryWrite(message);
        }

        return Task.CompletedTask;
    }

    public async Task SendSnapshotAsync(IRemoteEventSink sink)
    {
        var stale = _audioService.PlayingTrackCollection;
        if (stale is not null)
        {
            var dto = TrackCollectionMapper.ToTrackChangedDto(
                await RefreshAsync(stale), _audioService.PlayingTrackIndex);
            await sink.SendAsync(SseEvents.TrackChanged,
                JsonSerializer.Serialize(dto, SseJsonContext.Default.TrackChangedDto));
        }

        await sink.SendAsync(SseEvents.PlaybackStateChanged,
            JsonSerializer.Serialize(new PlaybackStateChangedDto(_audioService.State.ToString()),
                SseJsonContext.Default.PlaybackStateChangedDto));

        var volume = (int)Math.Round(_audioService.Volume * 100);
        await sink.SendAsync(SseEvents.VolumeChanged,
            JsonSerializer.Serialize(new VolumeStateDto(volume, _audioService.IsMuted),
                SseJsonContext.Default.VolumeStateDto));

        await sink.SendAsync(SseEvents.AppModeChanged,
            JsonSerializer.Serialize(new AppModeChangedDto(_shellState.CurrentModeId),
                SseJsonContext.Default.AppModeChangedDto));

        await sink.SendAsync(SseEvents.ThemeChanged,
            JsonSerializer.Serialize(new ThemeStateDto(_accentResolver.GetAccentHex()),
                SseJsonContext.Default.ThemeStateDto));

        foreach (var plugin in _plugins)
        {
            await plugin.OnClientConnectedAsync(sink);
        }
    }

    // Resolves the collection with its tracks hydrated, so the DTO pushed to web clients carries the
    // track list even though the desktop now browses with a track-less summary.
    public async Task<TrackCollection> RefreshAsync(TrackCollection collection)
    {
        foreach (var store in _trackStores)
        {
            var fresh = await store.GetHydratedItemAsync(collection.CollectionId);
            if (fresh is not null)
            {
                return fresh;
            }
        }

        return collection;
    }
}

internal sealed record SseConnection(Guid Id, ChannelReader<SseMessage> Reader, IRemoteEventSink Sink);

internal sealed class ChannelEventSink : IRemoteEventSink
{
    private readonly ChannelWriter<SseMessage> _writer;

    public ChannelEventSink(ChannelWriter<SseMessage> writer)
    {
        _writer = writer;
    }

    public Task SendAsync(string eventName, string json)
    {
        _writer.TryWrite(new SseMessage(eventName, json));
        return Task.CompletedTask;
    }
}