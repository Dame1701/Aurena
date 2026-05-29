// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

internal sealed class RoutingMediaPlayerEngine : IMediaPlayerEngine, IDisposable
{
    private readonly GStreamerPcmBridge _bridge;
    private readonly CrossfadeSettings _crossfadeSettings;
    private readonly Dictionary<string, Func<IMediaPlayerEngine>> _engineFactories;
    private readonly Lock _lock = new();
    private readonly ILogger<RoutingMediaPlayerEngine> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly CrossfadeOrchestrator _orchestrator;
    private readonly Timer _positionTimer;

    private IMediaPlayerEngine? _activeEngine;
    private ITrack? _activeTrack;
    private bool _isDisposed;
    private bool _isMuted;
    private ITrack? _pendingNextTrack;
    private float _userVolume = 1f;

    public RoutingMediaPlayerEngine(
        IEnumerable<IEngineContributor> contributors,
        CrossfadeOrchestrator orchestrator,
        CrossfadeSettings crossfadeSettings,
        IMemoryMessageBus messageBus,
        GStreamerPcmBridge bridge,
        IMediaPoolService mediaPoolService,
        ILogger<RoutingMediaPlayerEngine> logger)
    {
        _orchestrator = orchestrator;
        _crossfadeSettings = crossfadeSettings;
        _messageBus = messageBus;
        _bridge = bridge;
        _mediaPoolService = mediaPoolService;
        _logger = logger;

        _engineFactories = contributors
            .SelectMany(c => c.Extensions.Select(ext => (ext, c)))
            .ToDictionary(t => t.ext, t => (Func<IMediaPlayerEngine>)t.c.CreateEngine,
                StringComparer.OrdinalIgnoreCase);

        _orchestrator.FadeStarted += OnFadeStarted;
        _orchestrator.FadeCompleted += OnFadeCompleted;

        _messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged).BindToApplicationLifetime();

        _positionTimer = new Timer(_ => CheckCrossfadeThreshold(), null,
            TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100));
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
        _orchestrator.FadeStarted -= OnFadeStarted;
        _orchestrator.FadeCompleted -= OnFadeCompleted;
        _orchestrator.Dispose();

        Stop();
    }

    public event EventHandler<TrackId>? PlaybackFinished;
    public event EventHandler<PlayerState>? StateChanged;
    public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;

    public PlayerState State
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.State ?? PlayerState.NoMedia;
            }
        }
    }

    public float Position
    {
        get
        {
            lock (_lock)
            {
                return _activeEngine?.Position ?? 0f;
            }
        }
        set
        {
            IMediaPlayerEngine? engine;
            lock (_lock)
            {
                engine = _activeEngine;
            }

            if (engine == null)
            {
                return;
            }

            _bridge.PrepareSeek();
            engine.Position = value;
            _bridge.NotifySeek();
        }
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
                _userVolume = value;
            }

            _bridge.Volume = value;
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
            IMediaPlayerEngine? engine;
            lock (_lock)
            {
                _isMuted = value;
                engine = _activeEngine;
            }

            if (engine != null)
            {
                engine.IsMuted = value;
            }
        }
    }

    public void Load(ITrack track)
    {
        _orchestrator.Cancel();

        IMediaPlayerEngine? prevEngine;
        IMediaPlayerEngine? prevNext;
        lock (_lock)
        {
            prevNext = _orchestrator.NextEngine;
            prevEngine = _activeEngine;
            _activeEngine = null;
            _pendingNextTrack = null;
        }

        _orchestrator.ClearNext();
        _bridge.SetPrimary(null);

        var newEngine = CreateEngineFor(track.FilePath);
        newEngine.IsMuted = _isMuted;
        Subscribe(newEngine);

        lock (_lock)
        {
            _activeEngine = newEngine;
            _activeTrack = track;
        }

        _orchestrator.SetCurrent(newEngine);
        newEngine.Load(Resolve(track));

        if (newEngine is IPcmProviderEngine pce)
        {
            _bridge.SetPrimary(pce.Provider);
        }

        foreach (var e in new HashSet<IMediaPlayerEngine?> { prevEngine, prevNext })
        {
            if (e == null || e == newEngine)
            {
                continue;
            }

            Unsubscribe(e);
            e.Stop();
            (e as IDisposable)?.Dispose();
        }
    }

    public void Play()
    {
        IMediaPlayerEngine? engine;
        lock (_lock)
        {
            engine = _activeEngine;
        }

        _bridge.Play();
        engine?.Play();
    }

    public void Pause()
    {
        IMediaPlayerEngine? engine;
        lock (_lock)
        {
            engine = _activeEngine;
        }

        engine?.Pause();
        _bridge.Pause();
    }

    public void Stop()
    {
        _orchestrator.Cancel();

        IMediaPlayerEngine? prevEngine;
        IMediaPlayerEngine? prevNext;
        lock (_lock)
        {
            prevNext = _orchestrator.NextEngine;
            prevEngine = _activeEngine;
            _activeEngine = null;
            _activeTrack = null;
            _pendingNextTrack = null;
        }

        _orchestrator.ClearNext();
        _bridge.SetPrimary(null);

        foreach (var e in new HashSet<IMediaPlayerEngine?> { prevEngine, prevNext })
        {
            if (e == null)
            {
                continue;
            }

            Unsubscribe(e);
            e.Stop();
            (e as IDisposable)?.Dispose();
        }
    }

    public void PreloadNextTrack(ITrack? track)
    {
        if (!_crossfadeSettings.Enabled || track == null)
        {
            var staleNext = _orchestrator.NextEngine;
            _orchestrator.ClearNext();
            _bridge.ClearFade();
            lock (_lock)
            {
                _pendingNextTrack = null;
            }

            if (staleNext != null)
            {
                Unsubscribe(staleNext);
                staleNext.Stop();
                (staleNext as IDisposable)?.Dispose();
            }

            return;
        }

        lock (_lock)
        {
            _pendingNextTrack = track;
        }

        var engine = CreateEngineFor(track.FilePath);
        engine.IsMuted = _isMuted;
        Subscribe(engine);
        engine.Load(Resolve(track));

        if (engine is IPcmProviderEngine pce)
        {
            _bridge.SetFade(pce.Provider);
        }

        _orchestrator.SetNext(engine);
    }

    public void CommitCrossfade()
    {
        _orchestrator.ForceComplete();
    }

    // Tracks carry a pool-relative FilePath. Resolve to an absolute path only here, at the
    // moment of playback, wrapping the track so the per-format engine opens the real file.
    private ITrack Resolve(ITrack track)
    {
        var absolutePath = _mediaPoolService.ResolvePath(track);
        return absolutePath == track.FilePath ? track : new ResolvedTrack(track, absolutePath);
    }

    private sealed class ResolvedTrack(ITrack inner, string filePath) : ITrack
    {
        public TrackId Id => inner.Id;
        public string SourceId => inner.SourceId;
        public string Name => inner.Name;
        public int Index => inner.Index;
        public int DiscNumber => inner.DiscNumber;
        public TimeSpan Duration => inner.Duration;
        public string FilePath => filePath;
        public int SubsongIndex => inner.SubsongIndex;
    }

    private IMediaPlayerEngine CreateEngineFor(string filePath)
    {
        var ext = Path.GetExtension(filePath).TrimStart('.');
        if (_engineFactories.TryGetValue(ext, out var factory))
        {
            return factory();
        }

        _logger.LogWarning("No engine registered for '.{Extension}' — falling back to DummyMediaPlayerEngine", ext);
        return new DummyMediaPlayerEngine();
    }

    private void Subscribe(IMediaPlayerEngine engine)
    {
        engine.PlaybackFinished += OnEnginePlaybackFinished;
        engine.StateChanged += OnEngineStateChanged;
        engine.PositionChanged += OnEnginePositionChanged;
    }

    private void Unsubscribe(IMediaPlayerEngine engine)
    {
        engine.PlaybackFinished -= OnEnginePlaybackFinished;
        engine.StateChanged -= OnEngineStateChanged;
        engine.PositionChanged -= OnEnginePositionChanged;
    }

    private void CheckCrossfadeThreshold()
    {
        ITrack? track;
        IMediaPlayerEngine? engine;
        float userVol;

        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            track = _activeTrack;
            engine = _activeEngine;
            userVol = _userVolume;
        }

        if (engine == null || track == null || engine.State != PlayerState.Playing || engine.IsSeeking)
        {
            return;
        }

        var threshold = Math.Max(_crossfadeSettings.DurationSeconds, 1.0);

        if (!_crossfadeSettings.Enabled
            || _orchestrator.IsActive
            || !_orchestrator.HasNext
            || track.Duration.TotalSeconds <= 0
            || track.Duration.TotalSeconds < threshold * 2)
        {
            return;
        }

        var pos = engine.Position;
        var remainingSeconds = track.Duration.TotalSeconds * (1.0 - pos / 100.0);

        if (remainingSeconds <= threshold)
        {
            _orchestrator.Begin(userVol);
        }
    }

    private void OnFadeStarted(IMediaPlayerEngine incomingEngine)
    {
        lock (_lock)
        {
            _activeEngine = incomingEngine;
            _activeTrack = _pendingNextTrack;
        }
    }

    private void OnFadeCompleted(IMediaPlayerEngine outgoingEngine)
    {
        Unsubscribe(outgoingEngine);
        outgoingEngine.Stop();
        (outgoingEngine as IDisposable)?.Dispose();

        float userVol;
        lock (_lock)
        {
            _pendingNextTrack = null;
            userVol = _userVolume;
        }

        _bridge.Volume = userVol;
        _messageBus.Publish(new CrossfadeTrackAdvancedEvent());
    }

    private void OnEnginePlaybackFinished(object? sender, TrackId trackId)
    {
        if (_orchestrator.IsActive)
        {
            _orchestrator.ForceComplete();
            return;
        }

        _messageBus.Publish(new MediaEngineTrackPlaybackFinishedEvent(trackId));
    }

    private void OnEngineStateChanged(object? sender, PlayerState state)
    {
        IMediaPlayerEngine? active;
        lock (_lock)
        {
            active = _activeEngine;
        }

        if (sender == active)
        {
            _messageBus.PublishSync(new MediaPlayerStateChangedEvent(state));
        }
    }

    private void OnEnginePositionChanged(object? sender, (float Position, TimeSpan Duration) args)
    {
        ITrack? track;
        IMediaPlayerEngine? active;
        lock (_lock)
        {
            track = _activeTrack;
            active = _activeEngine;
        }

        if (sender == active && track != null)
        {
            _messageBus.Publish(new MediaEngineTrackPositionChangedEvent(track.Id, args.Position, args.Duration));
        }
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        _crossfadeSettings.Enabled = e.Enabled;
        _crossfadeSettings.DurationSeconds = e.DurationSeconds;

        if (!e.Enabled)
        {
            _orchestrator.Cancel();
            var staleNext = _orchestrator.NextEngine;
            _orchestrator.ClearNext();
            _bridge.ClearFade();

            if (staleNext != null)
            {
                Unsubscribe(staleNext);
                staleNext.Stop();
                (staleNext as IDisposable)?.Dispose();
            }
        }
    }
}