// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Applies ReplayGain-style loudness normalisation at playback. On each track change it caches the now-
// playing track's stored loudness and drives the PCM bridge's pre-EQ gain stage; when the user edits the
// Loudness settings it re-applies to that same current track right away (not the next one). Mirrors
// AutoEqualiserCoordinator: policy here, mechanism (the scalar multiply) in the bridge. The gain itself
// (album vs track, pre-amp, clip-prevention, fallback) is pure — see LoudnessGainMath.
//
// Both handlers run on this subscriber's serial bus lane, so the cached current-track state is lane-
// confined and needs no lock; the play mode is read from the play service and the bridge is written
// through its own lock.
internal sealed class LoudnessGainCoordinator
{
    private readonly IPcmBridge _bridge;
    private readonly ILogger<LoudnessGainCoordinator> _logger;
    private readonly ILoudnessService _loudnessService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAudioPlayService _playService;

    private Loudness? _currentLoudness;
    private TrackId _currentTrackId;
    private string _currentTrackName = string.Empty;
    private bool _hasCurrent;
    private LoudnessSettings _settings;

    public LoudnessGainCoordinator(
        IMemoryMessageBus messageBus,
        IPcmBridge bridge,
        ILoudnessService loudnessService,
        IAudioPlayService playService,
        LoudnessSettings settings,
        ILogger<LoudnessGainCoordinator> logger)
    {
        _bridge = bridge;
        _messageBus = messageBus;
        _loudnessService = loudnessService;
        _playService = playService;
        _settings = settings;
        _logger = logger;

        messageBus.Subscribe<MediaEngineTrackChangedEvent>(OnTrackChanged);
        messageBus.Subscribe<LoudnessSettingsChangedEvent>(OnSettingsChanged);
    }

    private void OnTrackChanged(MediaEngineTrackChangedEvent e)
    {
        var tracks = e.TrackCollection.OrderedTracks;
        if (e.NewTrackIndex < 0 || e.NewTrackIndex >= tracks.Count)
        {
            // A malformed event (out-of-range index) — forget the current track and run un-normalised.
            _hasCurrent = false;
            _currentLoudness = null;
            _currentTrackId = default;
            _currentTrackName = string.Empty;
            _bridge.LoudnessGain = 1f;
            return;
        }

        var track = tracks[e.NewTrackIndex];
        _currentLoudness = _loudnessService.GetLoudness(track.SourceId, track.Id);
        _currentTrackId = track.Id;
        _currentTrackName = track.Name;
        _hasCurrent = true;
        Apply();
    }

    private void OnSettingsChanged(LoudnessSettingsChangedEvent e)
    {
        // Snapshot the new settings into our own instance (reference swap is atomic on the lane) rather
        // than sharing the mutable DI singleton the UI writes.
        _settings = new LoudnessSettings
        {
            Enabled = e.Enabled,
            Mode = e.Mode,
            PreAmpDb = e.PreAmpDb,
            PreventClipping = e.PreventClipping,
            FallbackGainDb = e.FallbackGainDb
        };

        Apply();
    }

    private void Apply()
    {
        if (!_hasCurrent)
        {
            _bridge.LoudnessGain = 1f;
            return;
        }

        var shuffle = _playService.Shuffle;
        var loop = _playService.Loop;
        var gainDb = LoudnessGainMath.ComputeGainDb(_currentLoudness, _settings, shuffle, loop);
        var gain = LoudnessGainMath.ToLinear(gainDb);
        _bridge.LoudnessGain = gain;

        _logger.LogDebug(
            "[Loudness] '{Track}' gain {GainDb:0.0} dB (shuffle {Shuffle}, loop {Loop}) -> x{Factor:0.000}",
            _currentTrackName, gainDb, shuffle, loop, gain);

        // Report what was applied, not what was stored: the transport's readout is about the chain the audio
        // is actually going through, and pre-amp and clip-prevention have already moved this off the measured
        // figure. A track with no measurement carries a null origin — the gain is the fallback, not a reading.
        _messageBus.Publish(new LoudnessGainAppliedEvent(
            _currentTrackId, _settings.Enabled, gainDb, _currentLoudness?.Origin));
    }
}