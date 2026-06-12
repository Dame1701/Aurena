// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Remote.Dtos;
using Microsoft.Extensions.Hosting;

namespace Audora.Remote.Sse;

/// <summary>
///     Subscribes to the in-app message bus and fans each domain event out to all connected
///     SSE clients via the <see cref="SseConnectionManager" />.
/// </summary>
public sealed class SseEventRelay : BackgroundService
{
    private readonly SseConnectionManager _manager;
    private readonly IMemoryMessageBus _messageBus;

    public SseEventRelay(SseConnectionManager manager, IMemoryMessageBus messageBus)
    {
        _manager = manager;
        _messageBus = messageBus;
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
        _messageBus.SubscribeAsync<RemoteAccentChangedEvent>(OnAccentChangedAsync).BindToApplicationLifetime();

        return Task.CompletedTask;
    }

    private Task OnAccentChangedAsync(RemoteAccentChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.ThemeChanged,
            JsonSerializer.Serialize(new ThemeStateDto(e.AccentHex),
                SseJsonContext.Default.ThemeStateDto));
    }

    private Task OnJukeboxQueueChangedAsync(JukeboxQueueChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.JukeboxQueueChanged,
            JsonSerializer.Serialize(e.State, SseJsonContext.Default.JukeboxState));
    }

    private Task OnAppModeChangedAsync(AppModeChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.AppModeChanged,
            JsonSerializer.Serialize(new AppModeChangedDto(e.Mode.ToString().ToLowerInvariant()),
                SseJsonContext.Default.AppModeChangedDto));
    }

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.PlaybackStateChanged,
            JsonSerializer.Serialize(new PlaybackStateChangedDto(e.State.ToString()),
                SseJsonContext.Default.PlaybackStateChangedDto));
    }

    private async Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        var dto = TrackCollectionMapper.ToTrackChangedDto(
            await _manager.RefreshAsync(e.TrackCollection), e.NewTrackIndex);
        await _manager.BroadcastAsync(SseEvents.TrackChanged,
            JsonSerializer.Serialize(dto, SseJsonContext.Default.TrackChangedDto));
    }

    private Task OnPositionChangedAsync(MediaEngineTrackPositionChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.PositionChanged,
            JsonSerializer.Serialize(new PositionChangedDto(e.Position, e.Duration.TotalSeconds),
                SseJsonContext.Default.PositionChangedDto));
    }

    private Task OnVolumeChangedAsync(VolumeChangedEvent e)
    {
        return _manager.BroadcastAsync(SseEvents.VolumeChanged,
            JsonSerializer.Serialize(new VolumeStateDto((int)Math.Round(e.Volume * 100), e.IsMuted),
                SseJsonContext.Default.VolumeStateDto));
    }

    private async Task OnCollectionBrowsedAsync(MediaBrowserTrackCollectionChangedEvent e)
    {
        if (e.TrackCollection is null)
        {
            return;
        }

        var dto = TrackCollectionMapper.ToDto(await _manager.RefreshAsync(e.TrackCollection));
        await _manager.BroadcastAsync(SseEvents.CollectionBrowsed,
            JsonSerializer.Serialize(dto, SseJsonContext.Default.TrackCollectionDto));
    }
}