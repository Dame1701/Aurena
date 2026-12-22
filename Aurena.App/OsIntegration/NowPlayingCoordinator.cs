// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

/// <summary>
///     Projects what Aurena is playing onto the desktop's own now-playing surface, and turns that surface's
///     buttons back into playback. The second consumer of the four events <c>SseEventRelay</c> already
///     projects for the web remote — aimed at the local machine instead of a browser — so nothing new goes
///     on the bus for it.
///     <para>
///         Everything it knows is cached on its own serial bus lane and written only inside its handlers, so
///         it needs no lock. <see cref="OnCommandReceived" /> is the one entry point from outside that lane
///         (an OS callback thread): it writes nothing and calls <see cref="IAudioPlayService" /> directly,
///         exactly as <c>RemoteWebHandlers</c> does from an HTTP thread.
///     </para>
///     <para>
///         Every handler is registered with <see cref="IMemoryMessageBus.SubscribeAsync{T}" />, not
///         <c>Subscribe</c>. <see cref="MediaPlayerStateChangedEvent" /> is published with
///         <see cref="IMemoryMessageBus.PublishSync{T}" />, which runs <i>sync</i> handlers inline on the
///         engine's own thread — a sync handler here would put a blocking Objective-C or D-Bus call on the
///         audio thread on every play and pause.
///     </para>
/// </summary>
internal sealed class NowPlayingCoordinator
{
    private readonly INowPlayingBridge _bridge;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAudioPlayService _playService;
    private readonly List<IDisposable> _subscriptions = [];

    // Lane-owned: written only by the handlers below (and seeded in the constructor, before the instance
    // is reachable from anywhere else).
    private bool _acceptCommands;
    private bool _claimed;
    private TimeSpan _elapsed;
    private bool _muted;
    private PlayerState _state;
    private NowPlayingTrack? _track;
    private float? _volume;

    // The one field read off-lane — OnCommandReceived needs it to turn an absolute seek into the
    // percentage IAudioPlayService seeks in. A single long, written and read through Volatile so the
    // off-lane read is never torn; docs/message-bus.md, "off-lane reads".
    private long _durationTicks;

    public NowPlayingCoordinator(
        IMemoryMessageBus messageBus,
        INowPlayingBridge bridge,
        IAudioPlayService playService,
        OsIntegrationSettings settings)
    {
        _messageBus = messageBus;
        _bridge = bridge;
        _playService = playService;

        // Seeded from the play service rather than left blank, so enabling the surface mid-session shows
        // the real state straight away instead of an empty card waiting for the next event.
        _state = playService.State;
        _muted = playService.IsMuted;
        _volume = AdvertisableVolume(playService.Volume, playService.VolumeSource);

        _bridge.CommandReceived += OnCommandReceived;

        _subscriptions.Add(messageBus.SubscribeAsync<TrackChangedEvent>(OnTrackChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<MediaPlayerStateChangedEvent>(OnStateChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<MediaEngineTrackPositionChangedEvent>(OnPositionChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<MediaEngineSeekRequestedEvent>(OnSeekRequestedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<VolumeChangedEvent>(OnVolumeChangedAsync));
        _subscriptions.Add(messageBus.SubscribeAsync<OsIntegrationSettingsChangedEvent>(OnSettingsChangedAsync));

        ApplyClaim(settings.ShowNowPlaying, settings.RespondToMediaKeys);
    }

    /// <summary>
    ///     Hands the surface back and stops listening. Called from the shutdown sequence — both halves are
    ///     non-blocking, so this adds nothing to a quit that is already slow enough to be seen.
    ///     <para>
    ///         The subscriptions go first, so nothing new can arrive on the lane behind the release. Kept
    ///         <c>internal</c> for the same reason <c>AudioOutputCoordinator.ShutDown</c> is: it writes lane
    ///         state from the quit path, which is sound only because it is the one caller and it closes
    ///         every other way in first (AURBUS002 polices the public entry points it cannot audit).
    ///     </para>
    /// </summary>
    internal void ShutDown()
    {
        _bridge.CommandReceived -= OnCommandReceived;
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();

        if (!_claimed)
        {
            return;
        }

        _claimed = false;
        _bridge.Disable();
    }

    // ── Outward: the four events that already carry everything ───────────────────

    private Task OnTrackChangedAsync(TrackChangedEvent e)
    {
        _track = BuildTrack(e);
        _elapsed = TimeSpan.Zero;
        Volatile.Write(ref _durationTicks, _track?.Duration.Ticks ?? 0);

        if (!_claimed)
        {
            return Task.CompletedTask;
        }

        _bridge.SetTrack(_track);
        PushAnchor();
        return Task.CompletedTask;
    }

    private Task OnStateChangedAsync(MediaPlayerStateChangedEvent e)
    {
        _state = e.State;

        if (!_claimed)
        {
            return Task.CompletedTask;
        }

        // State first, then the anchor: the anchor's meaning depends on whether the bar should be running.
        _bridge.SetPlaybackState(_state);
        PushAnchor();
        return Task.CompletedTask;
    }

    // Recorded, never pushed. All three platforms interpolate the bar from the last anchor, so pushing at
    // 4 Hz would be a native call per tick that told them nothing they had not already worked out — and on
    // MPRIS it would be a property-change storm the spec deliberately avoids.
    private Task OnPositionChangedAsync(MediaEngineTrackPositionChangedEvent e)
    {
        Volatile.Write(ref _durationTicks, e.Duration.Ticks);
        _elapsed = ElapsedFrom(e.Position, e.Duration);
        return Task.CompletedTask;
    }

    private Task OnSeekRequestedAsync(MediaEngineSeekRequestedEvent e)
    {
        _elapsed = ElapsedFrom(e.Position, TimeSpan.FromTicks(Volatile.Read(ref _durationTicks)));

        if (!_claimed)
        {
            return Task.CompletedTask;
        }

        PushAnchor();
        return Task.CompletedTask;
    }

    private Task OnVolumeChangedAsync(VolumeChangedEvent e)
    {
        _volume = AdvertisableVolume(e.Volume, e.Source);
        _muted = e.IsMuted;

        if (!_claimed)
        {
            return Task.CompletedTask;
        }

        _bridge.SetVolume(_volume, _muted);
        return Task.CompletedTask;
    }

    private Task OnSettingsChangedAsync(OsIntegrationSettingsChangedEvent e)
    {
        ApplyClaim(e.ShowNowPlaying, e.RespondToMediaKeys);
        return Task.CompletedTask;
    }

    // ── Inward: the surface's own buttons ────────────────────────────────────────

    // Arrives on an arbitrary OS thread. It writes no lane state — it asks the play service, which owns
    // playback, exactly as the remote API's handlers do from an HTTP thread. The resulting state change
    // comes back round as an ordinary bus event, so the surface is updated by the handlers above rather
    // than from here.
    private void OnCommandReceived(object? sender, NowPlayingCommand command)
    {
        switch (command.Kind)
        {
            case NowPlayingCommandKind.Play:
                _playService.Play();
                break;
            case NowPlayingCommandKind.Pause:
                _playService.Pause();
                break;
            case NowPlayingCommandKind.Toggle:
                // Resolved here, against the state at the moment the key was pressed, because that is what
                // a media key and MPRIS PlayPause actually send.
                if (_playService.State == PlayerState.Playing)
                {
                    _playService.Pause();
                }
                else
                {
                    _playService.Play();
                }

                break;
            case NowPlayingCommandKind.Next:
                _playService.SkipNextTrack();
                break;
            case NowPlayingCommandKind.Previous:
                _playService.SkipPreviousTrack();
                break;
            case NowPlayingCommandKind.Stop:
                _playService.Stop();
                break;
            case NowPlayingCommandKind.Seek:
                SeekTo(command.Position);
                break;
            case NowPlayingCommandKind.SetVolume:
                SetVolume(command.Volume);
                break;
        }
    }

    private void SeekTo(TimeSpan position)
    {
        var durationTicks = Volatile.Read(ref _durationTicks);
        if (durationTicks <= 0)
        {
            // Nothing playing, or a source with no duration to seek within — an absolute offset means
            // nothing here, and clamping it to 0 would restart whatever is playing.
            return;
        }

        _playService.Position = Math.Clamp((float)(position.Ticks * 100.0 / durationTicks), 0f, 100f);
    }

    private void SetVolume(float volume)
    {
        _playService.Volume = Math.Clamp(volume, 0f, 1f);
        // Published for the same reason the remote API publishes it: the write goes straight to the service,
        // so nothing else would learn the level moved — the desktop fader included.
        _messageBus.Publish(new VolumeChangedEvent(
            _playService.Volume, _playService.IsMuted, _playService.VolumeSource));
    }

    // ── Claiming and releasing the surface ───────────────────────────────────────

    private void ApplyClaim(bool showNowPlaying, bool acceptCommands)
    {
        // A platform with nothing to talk to is never claimed, whatever the setting says — the setting is
        // the user's intent, and this is whether it can be honoured here.
        var wanted = showNowPlaying && _bridge.Capabilities != NowPlayingCapabilities.None;
        _acceptCommands = acceptCommands;

        if (!wanted)
        {
            if (!_claimed)
            {
                return;
            }

            _claimed = false;
            _bridge.Disable();
            return;
        }

        var wasClaimed = _claimed;
        _claimed = true;
        _bridge.Enable(_acceptCommands);

        if (!wasClaimed)
        {
            // Re-push everything we already know, so a surface claimed mid-album is populated immediately
            // rather than blank until the next track.
            _bridge.SetTrack(_track);
            _bridge.SetPlaybackState(_state);
            PushAnchor();
            _bridge.SetVolume(_volume, _muted);
        }
    }

    private void PushAnchor()
        => _bridge.SetPositionAnchor(
            _elapsed, TimeSpan.FromTicks(Volatile.Read(ref _durationTicks)), _state == PlayerState.Playing);

    // Aurena's one canonical position space is a percentage of real duration, so the conversion out of it
    // happens once, here. Each back-end then owns only its own unit — microseconds for MPRIS, TimeSpan for
    // the other two.
    private static TimeSpan ElapsedFrom(float percent, TimeSpan duration)
        => duration <= TimeSpan.Zero
            ? TimeSpan.Zero
            : TimeSpan.FromTicks((long)(Math.Clamp(percent, 0f, 100f) / 100.0 * duration.Ticks));

    // Null means "advertise no volume control". Under bit-perfect output the fader drives the DAC's own
    // volume (or nothing at all), and an OS slider there would be fighting the hardware over a level
    // Aurena does not own.
    private static float? AdvertisableVolume(float volume, AudioVolumeSource source)
        => source == AudioVolumeSource.App ? volume : null;

    private static NowPlayingTrack? BuildTrack(TrackChangedEvent e)
    {
        // The stopped signal (index -1, no collection), and the malformed pair that would otherwise index
        // out of range. Both mean "nothing playing" rather than an error.
        if (e.Collection is not { } collection
            || e.TrackIndex < 0
            || e.TrackIndex >= collection.OrderedTracks.Count)
        {
            return null;
        }

        var track = collection.OrderedTracks[e.TrackIndex];

        // The performing artist where the source hydrates one, else the collection's own attribution —
        // which for an album is the album artist. A visible gap the in-app UI does not expose; see
        // docs/os-media-integration-plan.md.
        var artist = (track as IDescribedTrack)?.ArtistName;
        if (string.IsNullOrWhiteSpace(artist))
        {
            artist = (collection as IAttributedCollection)?.Artist ?? string.Empty;
        }

        return new NowPlayingTrack(
            track.Id,
            track.Name,
            collection.Name,
            artist,
            track.Index,
            track.Duration,
            (collection as IArtworkCollection)?.ArtworkPath);
    }
}
