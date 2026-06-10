// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.TypedIds;

namespace Audora.Core;

// Shared shell for PCM-streaming engines (Album, Retro): owns player state, the events trio,
// position polling/throttling and provider lifecycle wiring, so a concrete engine only supplies
// how to create/tear down its provider and how Load/Play/Pause/Stop drive it. Position and
// duration come from the provider's own clock (IPcmSampleProvider.TryGetPosition).
public abstract class PcmProviderEngineBase : IPcmProviderEngine, IDisposable
{
    private const int PositionPollMs = 100;
    private const int PositionReportThrottleMs = 250;

    private readonly Lock _stateLock = new();
    private readonly Timer _positionTimer;
    private IPcmSampleProvider? _provider;
    private ITrack? _currentTrack;
    private PlayerState _state = PlayerState.NoMedia;
    private bool _isMuted;
    private float _volume = 1f;
    private DateTime _lastSeekTime = DateTime.MinValue;
    private DateTime _lastPositionReport = DateTime.MinValue;
    private bool _isDisposed;

    protected PcmProviderEngineBase()
    {
        _positionTimer = new Timer(
            _ => OnPositionTick(),
            null,
            TimeSpan.FromMilliseconds(PositionPollMs),
            TimeSpan.FromMilliseconds(PositionPollMs));
    }

    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;

    public IPcmSampleProvider? Provider
    {
        get
        {
            lock (_stateLock)
            {
                return _provider;
            }
        }
    }

    public PlayerState State
    {
        get
        {
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    public float Position
    {
        get
        {
            IPcmSampleProvider? provider;
            lock (_stateLock)
            {
                if (_isDisposed || _state == PlayerState.NoMedia)
                {
                    return 0f;
                }

                provider = _provider;
            }

            if (provider != null && provider.TryGetPosition(out var pos, out var duration) && duration.TotalSeconds > 0)
            {
                return (float)Math.Clamp(pos.TotalSeconds / duration.TotalSeconds * 100.0, 0.0, 100.0);
            }

            return 0f;
        }
        set
        {
            IPcmSampleProvider? provider;
            lock (_stateLock)
            {
                if (_isDisposed)
                {
                    return;
                }

                provider = _provider;
                _lastSeekTime = DateTime.UtcNow;
            }

            if (OnSeekRequested(value))
            {
                return;
            }

            if (provider != null && provider.TryGetPosition(out _, out var duration) && duration > TimeSpan.Zero)
            {
                provider.Seek(duration * Math.Clamp(value / 100.0, 0.0, 1.0));
            }
        }
    }

    public TimeSpan Duration
    {
        get
        {
            IPcmSampleProvider? provider;
            lock (_stateLock)
            {
                provider = _provider;
            }

            if (provider == null)
            {
                return TimeSpan.Zero;
            }

            provider.TryGetPosition(out _, out var duration);
            return duration;
        }
    }

    public virtual float Volume
    {
        get
        {
            lock (_stateLock)
            {
                return _volume;
            }
        }
        set
        {
            lock (_stateLock)
            {
                _volume = Math.Clamp(value, 0f, 1f);
            }
        }
    }

    public virtual bool IsMuted
    {
        get
        {
            lock (_stateLock)
            {
                return _isMuted;
            }
        }
        set
        {
            lock (_stateLock)
            {
                _isMuted = value;
            }
        }
    }

    public virtual bool IsSeeking => false;

    public abstract void Load(ITrack track);
    public abstract void Play();
    public abstract void Pause();
    public abstract void Stop();

    public virtual void PreloadNextTrack(ITrack? track)
    {
    }

    public virtual void CommitCrossfade()
    {
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _positionTimer.Dispose();
        DisposeProvider(SetActiveProvider(null, null));
    }

    protected bool IsDisposed
    {
        get
        {
            lock (_stateLock)
            {
                return _isDisposed;
            }
        }
    }

    protected ITrack? ActiveTrack
    {
        get
        {
            lock (_stateLock)
            {
                return _currentTrack;
            }
        }
    }

    // Album suppresses position reports briefly after a seek (GStreamer reports a stale position
    // mid-flush); engines that seek instantly leave this at zero.
    protected virtual int SeekSettleMs => 0;

    // Swap in a new provider (or null) and the track it plays, wiring EndReached on the new one
    // and unwiring the old. Returns the previous provider so the caller can drop any
    // provider-specific subscriptions and dispose it (pass it to DisposeProvider).
    protected IPcmSampleProvider? SetActiveProvider(IPcmSampleProvider? provider, ITrack? track)
    {
        IPcmSampleProvider? old;
        lock (_stateLock)
        {
            old = _provider;
            _provider = provider;
            _currentTrack = track;
            _lastSeekTime = DateTime.MinValue;
        }

        if (old != null)
        {
            old.EndReached -= HandleEndReached;
        }

        if (provider != null)
        {
            provider.EndReached += HandleEndReached;
        }

        return old;
    }

    protected void UpdateState(PlayerState newState)
    {
        PlayerState previous;
        lock (_stateLock)
        {
            previous = _state;
            _state = newState;
        }

        if (previous != newState)
        {
            StateChanged?.Invoke(this, newState);
        }
    }

    protected void RaisePlaybackFinished(ITrack track)
    {
        PlaybackFinished?.Invoke(this, track.Id);
    }

    // How the concrete engine disposes a provider it created, including any provider-specific
    // event unsubscriptions. EndReached is already unwired by SetActiveProvider.
    protected abstract void DisposeProvider(IPcmSampleProvider? provider);

    // Lets an engine service a seek itself (e.g. restart-from-zero) instead of the default
    // position seek; return true when handled.
    protected virtual bool OnSeekRequested(float positionPercent)
    {
        return false;
    }

    // Raised when the provider reports end-of-stream; default just notifies listeners.
    protected virtual void OnProviderEndReached()
    {
        var track = ActiveTrack;
        if (track != null)
        {
            RaisePlaybackFinished(track);
        }
    }

    // Whether position should be reported on this tick (e.g. suppress while fast-forwarding).
    protected virtual bool CanReportPosition()
    {
        return true;
    }

    private void HandleEndReached(object? sender, EventArgs e)
    {
        OnProviderEndReached();
    }

    private void OnPositionTick()
    {
        IPcmSampleProvider? provider;
        lock (_stateLock)
        {
            if (_isDisposed || _currentTrack == null || _state != PlayerState.Playing)
            {
                return;
            }

            if ((DateTime.UtcNow - _lastSeekTime).TotalMilliseconds < SeekSettleMs)
            {
                return;
            }

            provider = _provider;
        }

        if (!CanReportPosition() || provider == null ||
            !provider.TryGetPosition(out var pos, out var duration) || duration.TotalSeconds <= 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastPositionReport).TotalMilliseconds < PositionReportThrottleMs)
        {
            return;
        }

        _lastPositionReport = now;
        var percent = (float)Math.Clamp(pos.TotalSeconds / duration.TotalSeconds * 100.0, 0.0, 100.0);
        PositionChanged?.Invoke(this, (percent, duration));
    }
}
