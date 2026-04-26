// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using GLib;
using Gst;
using DateTime = System.DateTime;
using GstState = Gst.State;

namespace Audora.Infrastructure.Services;

internal readonly record struct EngineSnapshot(
    Element? Playbin,
    double UserVolume,
    bool IsMuted,
    bool IsDisposed);

internal sealed class CrossfadeTransition
{
    public required Element NextPlaybin { get; init; }
    public required Bus NextBus { get; init; }
    public required Track NextTrack { get; init; }
    public Element? NextEqualizer { get; init; }
    public Element? NextAudioFilter { get; init; }
}

internal sealed class GStreamerCrossfadeController : IDisposable
{
    private const int FadeIntervalMs = 50;

    private readonly CrossfadeSettings _settings;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Func<EngineSnapshot> _getSnapshot;
    private readonly MessageHandler _busHandler;
    private readonly MessageHandler _nextBusHandler;
    private readonly Lock _lock = new();

    private bool _crossfadeActive;
    private DateTime _crossfadeStartTime;
    private Timer? _fadeTimer;

    private Element? _nextPlaybin;
    private Bus? _nextBus;
    private Track? _nextTrack;
    private Element? _nextEqualizer;
    private Element? _nextAudioFilter;

    public event Action<CrossfadeTransition>? Completed;

    public GStreamerCrossfadeController(
        CrossfadeSettings settings,
        IMemoryMessageBus messageBus,
        Func<EngineSnapshot> getSnapshot,
        MessageHandler busHandler,
        MessageHandler nextBusHandler)
    {
        _settings = settings;
        _messageBus = messageBus;
        _getSnapshot = getSnapshot;
        _busHandler = busHandler;
        _nextBusHandler = nextBusHandler;
    }

    public bool IsActive
    {
        get
        {
            lock (_lock)
            {
                return _crossfadeActive;
            }
        }
    }

    public Element? NextPlaybin
    {
        get
        {
            lock (_lock)
            {
                return _nextPlaybin;
            }
        }
    }

    public Track? NextTrack
    {
        get
        {
            lock (_lock)
            {
                return _nextTrack;
            }
        }
    }

    public void SetNext(Element nextPlaybin, Bus nextBus, Track track, Element? equalizer, Element? audioFilter)
    {
        lock (_lock)
        {
            _nextPlaybin = nextPlaybin;
            _nextBus = nextBus;
            _nextTrack = track;
            _nextEqualizer = equalizer;
            _nextAudioFilter = audioFilter;
        }
    }

    public void ClearNext()
    {
        Element? nextPlaybin;
        Bus? nextBus;

        lock (_lock)
        {
            nextPlaybin = _nextPlaybin;
            nextBus = _nextBus;
            _nextPlaybin = null;
            _nextBus = null;
            _nextTrack = null;
            _nextEqualizer = null;
            _nextAudioFilter = null;
        }

        if (nextBus != null)
        {
            nextBus.Message -= _nextBusHandler;
            nextBus.RemoveSignalWatch();
            Idle.Add(() =>
            {
                nextBus.Dispose();
                return false;
            });
        }

        if (nextPlaybin != null)
        {
            nextPlaybin.SetState(GstState.Null);
            nextPlaybin.Dispose();
        }
    }

    public void Begin()
    {
        // Read engine state outside the lock to avoid lock ordering issues.
        var snap = _getSnapshot();

        Element? nextPlaybin;
        lock (_lock)
        {
            if (_crossfadeActive || _nextPlaybin == null || snap.IsDisposed)
            {
                return;
            }

            _crossfadeActive = true;
            _crossfadeStartTime = DateTime.UtcNow;
            nextPlaybin = _nextPlaybin;
        }

        nextPlaybin?.SetState(GstState.Playing);

        _messageBus.Publish(new CrossfadeStartedEvent());

        var timer = new Timer(
            _ => FadeTimerTick(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(FadeIntervalMs));

        lock (_lock)
        {
            if (_crossfadeActive)
            {
                _fadeTimer = timer;
            }
            else
            {
                timer.Dispose();
            }
        }
    }

    public void Cancel()
    {
        Timer? timerToDispose;

        lock (_lock)
        {
            if (!_crossfadeActive)
            {
                return;
            }

            _crossfadeActive = false;
            timerToDispose = _fadeTimer;
            _fadeTimer = null;
        }

        // Dispose outside the lock — Timer.Dispose waits for in-flight callbacks
        // which themselves acquire _lock, causing deadlock if held here.
        timerToDispose?.Dispose();

        var snap = _getSnapshot();
        if (snap.Playbin != null)
        {
            try { snap.Playbin["volume"] = snap.IsMuted ? 0.0 : snap.UserVolume; }
            catch { /* ignore */ }

            try { snap.Playbin["mute"] = snap.IsMuted; }
            catch { /* ignore */ }
        }
    }

    public void ForceComplete()
    {
        Complete();
    }

    public void Dispose()
    {
        _fadeTimer?.Dispose();
        _fadeTimer = null;
        ClearNext();
    }

    private void FadeTimerTick()
    {
        // Read engine state outside the lock to avoid lock ordering issues.
        var snap = _getSnapshot();

        double elapsed, duration;
        Element? nextPlaybin;

        lock (_lock)
        {
            if (!_crossfadeActive)
            {
                return;
            }

            elapsed = (DateTime.UtcNow - _crossfadeStartTime).TotalSeconds;
            duration = Math.Max(_settings.DurationSeconds, 1);
            nextPlaybin = _nextPlaybin;
        }

        if (snap.IsDisposed || snap.Playbin == null || nextPlaybin == null)
        {
            Complete();
            return;
        }

        var progress = Math.Clamp(elapsed / duration, 0.0, 1.0);

        try { snap.Playbin["volume"] = snap.UserVolume * (1.0 - progress); }
        catch { /* ignore */ }

        try { nextPlaybin["volume"] = snap.UserVolume * progress; }
        catch { /* ignore */ }

        if (progress >= 1.0)
        {
            Complete();
        }
    }

    private void Complete()
    {
        Element? nextPlaybin;
        Bus? nextBus;
        Track? nextTrack;
        Element? nextEqualizer;
        Element? nextAudioFilter;
        Timer? timerToDispose;

        lock (_lock)
        {
            if (!_crossfadeActive)
            {
                return;
            }

            _crossfadeActive = false;
            timerToDispose = _fadeTimer;
            _fadeTimer = null;

            nextPlaybin = _nextPlaybin;
            nextBus = _nextBus;
            nextTrack = _nextTrack;
            nextEqualizer = _nextEqualizer;
            nextAudioFilter = _nextAudioFilter;

            _nextPlaybin = null;
            _nextBus = null;
            _nextTrack = null;
            _nextEqualizer = null;
            _nextAudioFilter = null;
        }

        // Dispose outside the lock — see Cancel() comment.
        timerToDispose?.Dispose();

        if (nextPlaybin == null || nextBus == null || nextTrack == null)
        {
            return;
        }

        // Rewire bus before notifying the engine so no messages are dropped.
        nextBus.Message -= _nextBusHandler;
        nextBus.Message += _busHandler;

        Completed?.Invoke(new CrossfadeTransition
        {
            NextPlaybin = nextPlaybin,
            NextBus = nextBus,
            NextTrack = nextTrack,
            NextEqualizer = nextEqualizer,
            NextAudioFilter = nextAudioFilter,
        });
    }
}
