// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Audora.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using GstState = Gst.State;

namespace Album.Plugin.Engine;

internal sealed class AlbumMediaPlayerEngine : IPcmProviderEngine, IDisposable
{
    private const int PositionUpdateThrottleMs = 250;
    private const int SeekSettleMs = 500;

    private readonly Lock _lock = new();
    private readonly ILogger<AlbumMediaPlayerEngine> _logger;
    private readonly Timer _positionTimer;
    private ITrack? _currentTrack;
    private TimeSpan _effectiveDuration;
    private bool _isDisposed;
    private bool _isMuted;
    private DateTime _lastPositionUpdate = DateTime.MinValue;
    private DateTime _lastSeekTime = DateTime.MinValue;

    private AlbumPcmProvider? _provider;
    private PlayerState _state = PlayerState.NoMedia;
    private float _userVolume = 1f;

    public AlbumMediaPlayerEngine(
        GStreamerRuntime runtime,
        ILogger<AlbumMediaPlayerEngine> logger)
    {
        _ = runtime;
        _logger = logger;

        _positionTimer = new Timer(
            _ => CheckPosition(),
            null,
            TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(100));
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _positionTimer.Dispose();

        AlbumPcmProvider? provider;
        lock (_lock)
        {
            provider = _provider;
            _provider = null;
        }

        if (provider != null)
        {
            provider.StateChanged -= OnProviderStateChanged;
            provider.Error -= OnProviderError;
            provider.EndReached -= OnProviderEndReached;
            provider.Dispose();
        }
    }

    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;

    public IPcmSampleProvider? Provider
    {
        get
        {
            lock (_lock)
            {
                return _provider;
            }
        }
    }

    public PlayerState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    public float Position
    {
        get
        {
            AlbumPcmProvider? provider;
            ITrack? track;
            lock (_lock)
            {
                if (_isDisposed || _state == PlayerState.NoMedia)
                {
                    return 0;
                }

                provider = _provider;
                track = _currentTrack;
            }

            if (provider == null || track == null)
            {
                return 0;
            }

            var duration = ResolveEffectiveDuration(provider, track);
            if (duration.TotalSeconds <= 0)
            {
                return 0;
            }

            if (provider.QueryPosition(out var pos))
            {
                return (float)(pos.TotalSeconds / duration.TotalSeconds * 100);
            }

            return 0;
        }
        set
        {
            AlbumPcmProvider? provider;
            ITrack? track;
            lock (_lock)
            {
                if (_isDisposed)
                {
                    return;
                }

                provider = _provider;
                track = _currentTrack;
                _lastSeekTime = DateTime.UtcNow;
            }

            if (provider == null || track == null)
            {
                return;
            }

            provider.Seek(value, ResolveEffectiveDuration(provider, track));
        }
    }

    // The decoder-queried duration is the single source of truth for the playing timeline, so
    // position %, seek, and the broadcast duration all share one ruler (the scan estimate in
    // track.Duration can disagree, which made seeks land off the trackbar position). Falls back
    // to the scan estimate only until the stream has prerolled and a real duration is queryable.
    public TimeSpan Duration
    {
        get
        {
            AlbumPcmProvider? provider;
            ITrack? track;
            lock (_lock)
            {
                provider = _provider;
                track = _currentTrack;
            }

            return provider == null || track == null ? TimeSpan.Zero : ResolveEffectiveDuration(provider, track);
        }
    }

    private TimeSpan ResolveEffectiveDuration(AlbumPcmProvider provider, ITrack track)
    {
        lock (_lock)
        {
            if (_effectiveDuration > TimeSpan.Zero)
            {
                return _effectiveDuration;
            }
        }

        if (provider.QueryDuration(out var queried) && queried > TimeSpan.Zero)
        {
            lock (_lock)
            {
                _effectiveDuration = queried;
            }

            return queried;
        }

        return track.Duration;
    }

    public float Volume
    {
        get
        {
            lock (_lock)
            {
                return _userVolume;
            }
        }
        set
        {
            lock (_lock)
            {
                _userVolume = Math.Clamp(value, 0f, 1f);
            }
        }
    }

    public bool IsMuted
    {
        get
        {
            lock (_lock)
            {
                return _isMuted;
            }
        }
        set
        {
            lock (_lock)
            {
                _isMuted = value;
            }
        }
    }

    public void Load(ITrack track)
    {
        AlbumPcmProvider? oldProvider;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            oldProvider = _provider;
            _provider = null;
            _currentTrack = null;
        }

        if (oldProvider != null)
        {
            oldProvider.StateChanged -= OnProviderStateChanged;
            oldProvider.Error -= OnProviderError;
            oldProvider.EndReached -= OnProviderEndReached;
            oldProvider.Dispose();
        }

        if (!IsPlayableSource(track.FilePath))
        {
            _logger.LogWarning("Album engine: track source not found: '{FilePath}'", track.FilePath);
            lock (_lock)
            {
                _currentTrack = track;
            }

            UpdateState(PlayerState.NoMedia);
            return;
        }

        var newProvider = new AlbumPcmProvider(track.FilePath);
        newProvider.StateChanged += OnProviderStateChanged;
        newProvider.Error += OnProviderError;
        newProvider.EndReached += OnProviderEndReached;

        lock (_lock)
        {
            _currentTrack = track;
            _provider = newProvider;
            _effectiveDuration = TimeSpan.Zero;
            _lastSeekTime = DateTime.MinValue;
        }

        UpdateState(PlayerState.Paused);
    }

    // Local tracks must exist on disk; streamed tracks (e.g. podcast enclosures) carry an
    // http(s) URL that playbin opens directly, so don't gate those on File.Exists.
    private static bool IsPlayableSource(string filePath)
    {
        return (System.Uri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
               || File.Exists(filePath);
    }

    public void Play()
    {
        AlbumPcmProvider? provider;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            provider = _provider;
        }

        provider?.Play();
        UpdateState(PlayerState.Playing);
    }

    public void Pause()
    {
        AlbumPcmProvider? provider;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            provider = _provider;
        }

        provider?.Pause();
        UpdateState(PlayerState.Paused);
    }

    public void Stop()
    {
        AlbumPcmProvider? oldProvider;
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            oldProvider = _provider;
            _provider = null;
            _currentTrack = null;
            _effectiveDuration = TimeSpan.Zero;
        }

        if (oldProvider != null)
        {
            oldProvider.StateChanged -= OnProviderStateChanged;
            oldProvider.Error -= OnProviderError;
            oldProvider.EndReached -= OnProviderEndReached;
            oldProvider.Dispose();
        }

        UpdateState(PlayerState.NoMedia);
    }

    public void PreloadNextTrack(ITrack? track)
    {
    }

    public void CommitCrossfade()
    {
    }

    private void OnProviderStateChanged(GstState newState)
    {
        var mapped = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
        };

        UpdateState(mapped);
    }

    private void OnProviderError(string message, string debug)
    {
        _logger.LogError("Album engine: pipeline error: {Error} | Debug: {Debug}", message, debug);
        UpdateState(PlayerState.NoMedia);
    }

    private void OnProviderEndReached(object? sender, EventArgs e)
    {
        ITrack? track;
        lock (_lock)
        {
            track = _currentTrack;
        }

        if (track != null)
        {
            PlaybackFinished?.Invoke(this, track.Id);
        }
    }

    private void UpdateState(PlayerState newState)
    {
        PlayerState prev;
        lock (_lock)
        {
            prev = _state;
            _state = newState;
        }

        if (prev != newState)
        {
            StateChanged?.Invoke(this, newState);
        }
    }

    private void CheckPosition()
    {
        AlbumPcmProvider? provider;
        ITrack? track;

        lock (_lock)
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
            track = _currentTrack;
        }

        if (provider == null || track == null)
        {
            return;
        }

        var duration = ResolveEffectiveDuration(provider, track);
        if (duration.TotalSeconds <= 0)
        {
            return;
        }

        if (!provider.QueryPosition(out var pos))
        {
            return;
        }

        var posPercent = (float)(pos.TotalSeconds / duration.TotalSeconds * 100);

        var now = DateTime.UtcNow;
        if ((now - _lastPositionUpdate).TotalMilliseconds >= PositionUpdateThrottleMs)
        {
            _lastPositionUpdate = now;
            PositionChanged?.Invoke(this, (posPercent, duration));
        }
    }
}