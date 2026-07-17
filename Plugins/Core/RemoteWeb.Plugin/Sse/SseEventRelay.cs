// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Hosting;
using RemoteWeb.Plugin.Dtos;

namespace RemoteWeb.Plugin.Sse;

/// <summary>
///     Subscribes to the in-app message bus and fans each domain event out to all connected
///     SSE clients via the <see cref="SseConnectionManager" />.
/// </summary>
internal sealed class SseEventRelay : BackgroundService
{
    private readonly IAudioPlayService _audioService;
    private readonly SseConnectionManager _manager;
    private readonly IMemoryMessageBus _messageBus;

    public SseEventRelay(SseConnectionManager manager, IMemoryMessageBus messageBus, IAudioPlayService audioService)
    {
        _manager = manager;
        _messageBus = messageBus;
        _audioService = audioService;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _messageBus.SubscribeAsync<MediaPlayerStateChangedEvent>(OnStateChangedAsync);
        _messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync);
        _messageBus.SubscribeAsync<PlayingCollectionRefreshedEvent>(OnPlayingCollectionRefreshedAsync);
        _messageBus.SubscribeAsync<MediaEngineTrackPositionChangedEvent>(OnPositionChangedAsync);
        _messageBus.SubscribeAsync<VolumeChangedEvent>(OnVolumeChangedAsync);
        _messageBus.SubscribeAsync<MediaBrowserTrackCollectionChangedEvent>(OnCollectionBrowsedAsync);
        _messageBus.SubscribeAsync<ShellModeChangedEvent>(OnShellModeChangedAsync);
        _messageBus.SubscribeAsync<AccentColourChangedEvent>(OnAccentChangedAsync);

        return Task.CompletedTask;
    }

    private Task OnAccentChangedAsync(AccentColourChangedEvent e)
        => _manager.BroadcastAsync(SseEvents.ThemeChanged,
            JsonSerializer.Serialize(new ThemeStateDto(e.AccentHex),
                SseJsonContext.Default.ThemeStateDto));

    private Task OnShellModeChangedAsync(ShellModeChangedEvent e)
        => _manager.BroadcastAsync(SseEvents.AppModeChanged,
            JsonSerializer.Serialize(new AppModeChangedDto(e.Mode?.Id ?? "player"),
                SseJsonContext.Default.AppModeChangedDto));

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
        => _manager.BroadcastAsync(SseEvents.PlaybackStateChanged,
            JsonSerializer.Serialize(new PlaybackStateChangedDto(e.State.ToString()),
                SseJsonContext.Default.PlaybackStateChangedDto));

    private async Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        var dto = TrackCollectionMapper.ToTrackChangedDto(
            await _manager.RefreshAsync(e.TrackCollection), e.NewTrackIndex);
        await _manager.BroadcastAsync(SseEvents.TrackChanged,
            JsonSerializer.Serialize(dto, SseJsonContext.Default.TrackChangedDto));
    }

    // The playing collection's track set changed in place — same collection, no new play — e.g. the
    // retro min-subsong-duration filter was applied, dropping or restoring subsongs. Re-push it so every
    // connected client's track list updates live, matching the desktop (which refilters its open list in
    // place) instead of forcing a page reload. RefreshAsync re-hydrates through the current filter and the
    // index is unchanged by a refresh, so this produces the same frame a reconnecting client gets from the
    // initial snapshot. Ignored when the refreshed collection is not the one playing.
    private async Task OnPlayingCollectionRefreshedAsync(PlayingCollectionRefreshedEvent e)
    {
        if (_audioService.PlayingTrackCollection is not { } playing
            || playing.CollectionId != e.Collection.CollectionId)
        {
            return;
        }

        var dto = TrackCollectionMapper.ToTrackChangedDto(
            await _manager.RefreshAsync(e.Collection), _audioService.PlayingTrackIndex);
        await _manager.BroadcastAsync(SseEvents.TrackChanged,
            JsonSerializer.Serialize(dto, SseJsonContext.Default.TrackChangedDto));
    }

    private Task OnPositionChangedAsync(MediaEngineTrackPositionChangedEvent e)
        => _manager.BroadcastAsync(SseEvents.PositionChanged,
            JsonSerializer.Serialize(new PositionChangedDto(e.Position, e.Duration.TotalSeconds),
                SseJsonContext.Default.PositionChangedDto));

    private Task OnVolumeChangedAsync(VolumeChangedEvent e)
        => _manager.BroadcastAsync(SseEvents.VolumeChanged,
            JsonSerializer.Serialize(new VolumeStateDto((int)Math.Round(e.Volume * 100), e.IsMuted),
                SseJsonContext.Default.VolumeStateDto));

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