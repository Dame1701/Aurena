// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.TypedIds;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroMediaPlayerEngine : IPcmProviderEngine, IDisposable
{
    private const int SampleRate = 44100;
    private const int ChannelCount = 2;

    private readonly Lock _lock = new();
    private readonly ILogger<RetroMediaPlayerEngine> _logger;
    private readonly RetroAgentRegistry _registry;
    private readonly RetroFormatsSettings _settings;
    private ITrack? _currentTrack;
    private long _elapsedMs;

    private RetroPcmProvider? _host;
    private Timer? _positionTimer;
    private PlayerState _state = PlayerState.NoMedia;
    private TimeSpan _totalDuration;

    public RetroMediaPlayerEngine(
        ILogger<RetroMediaPlayerEngine> logger,
        RetroAgentRegistry registry,
        RetroFormatsSettings settings)
    {
        _logger = logger;
        _registry = registry;
        _settings = settings;
    }

    public IReadOnlySet<string> Extensions => _registry.Extensions;

    public void Dispose()
    {
        lock (_lock)
        {
            TearDown();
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
                return _host;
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
            lock (_lock)
            {
                var total = _totalDuration.TotalSeconds;
                if (total <= 0)
                {
                    return 0f;
                }

                return (float)Math.Clamp(_elapsedMs / 1000.0 / total * 100.0, 0.0, 100.0);
            }
        }
        set
        {
            if (value == 0f)
            {
                RestartCurrentSound();
                return;
            }

            lock (_lock)
            {
                if (_host == null || _totalDuration == TimeSpan.Zero)
                {
                    return;
                }

                var targetTime = TimeSpan.FromSeconds(value / 100.0 * _totalDuration.TotalSeconds);
                _host.Seek(targetTime);
                _elapsedMs = (long)targetTime.TotalMilliseconds;
            }
        }
    }

    public float Volume { get; set; } = 1f;

    public bool IsMuted { get; set; }

    public bool IsSeeking
    {
        get
        {
            lock (_lock)
            {
                return _host?.IsFastForwarding == true;
            }
        }
    }

    public TimeSpan Duration
    {
        get
        {
            lock (_lock)
            {
                return _totalDuration;
            }
        }
    }

    public void Load(ITrack track)
    {
        RetroPcmProvider? newHost = null;
        lock (_lock)
        {
            TearDown();

            var agent = _registry.CreateAgent(track.FilePath);
            if (agent is null)
            {
                _logger.LogWarning("No retro agent found for '{Path}'", track.FilePath);
                return;
            }

            try
            {
                _host = new RetroPcmProvider(agent, track.FilePath, track.SubsongIndex,
                    stereoSeparation: _settings.StereoSeparation);
                _host.EndReached += OnProviderEndReached;
                _currentTrack = track;
                _totalDuration = _host.Duration;
                _state = PlayerState.Paused;
                _elapsedMs = 0;
                newHost = _host;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load retro track '{Path}'", track.FilePath);
                TearDown();
            }
        }

        newHost?.StartRendering();
    }

    public void Play()
    {
        RetroPcmProvider? host;
        lock (_lock)
        {
            if (_host is null)
            {
                return;
            }

            _state = PlayerState.Playing;
            _positionTimer?.Dispose();
            _positionTimer = new Timer(_ => TickPosition(), null, TimeSpan.FromMilliseconds(250),
                TimeSpan.FromMilliseconds(250));
            host = _host;
        }

        host.StartRendering();
        StateChanged?.Invoke(this, PlayerState.Playing);
    }

    public void Pause()
    {
        RetroPcmProvider? host;
        lock (_lock)
        {
            if (_host is null)
            {
                return;
            }

            _state = PlayerState.Paused;
            _positionTimer?.Dispose();
            _positionTimer = null;
            host = _host;
        }

        host.StopRendering();
        StateChanged?.Invoke(this, PlayerState.Paused);
    }

    public void Stop()
    {
        lock (_lock)
        {
            TearDown();
        }

        StateChanged?.Invoke(this, PlayerState.NoMedia);
    }

    public void PreloadNextTrack(ITrack? track)
    {
    }

    public void CommitCrossfade()
    {
    }

    private void RestartCurrentSound()
    {
        lock (_lock)
        {
            _host?.RestartSound(_currentTrack?.SubsongIndex ?? 0);
            _elapsedMs = 0;
        }
    }

    private void OnProviderEndReached(object? sender, EventArgs e)
    {
        ITrack? track;
        lock (_lock)
        {
            track = _currentTrack;
            _state = PlayerState.NoMedia;
            _positionTimer?.Dispose();
            _positionTimer = null;
        }

        StateChanged?.Invoke(this, PlayerState.NoMedia);

        if (track is not null)
        {
            PlaybackFinished?.Invoke(this, track.Id);
        }
    }

    private void TearDown()
    {
        _positionTimer?.Dispose();
        _positionTimer = null;

        if (_host is not null)
        {
            _host.EndReached -= OnProviderEndReached;
        }

        _host?.Dispose();
        _host = null;
        _currentTrack = null;
        _totalDuration = TimeSpan.Zero;
        _state = PlayerState.NoMedia;
        _elapsedMs = 0;
    }

    private void TickPosition()
    {
        ITrack? track;
        float pos;
        TimeSpan duration;
        lock (_lock)
        {
            if (_state != PlayerState.Playing || _host?.IsFastForwarding == true)
            {
                return;
            }

            _elapsedMs += 250;
            track = _currentTrack;
            duration = _totalDuration;
            var total = duration.TotalSeconds;
            pos = total > 0 ? (float)Math.Clamp(_elapsedMs / 1000.0 / total * 100.0, 0.0, 100.0) : 0f;
        }

        if (track is not null)
        {
            PositionChanged?.Invoke(this, (pos, duration));
        }
    }
}