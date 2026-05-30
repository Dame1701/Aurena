// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;

namespace Audora.Infrastructure.Services;

internal sealed class CrossfadeOrchestrator : IDisposable
{
    private const int FadeIntervalMs = 50;
    private readonly GStreamerPcmBridge _bridge;
    private readonly Lock _lock = new();
    private readonly IMemoryMessageBus _messageBus;

    private bool _active;

    private IMediaPlayerEngine? _currentEngine;
    private double _fadeSeconds;
    private DateTime _fadeStartTime;
    private Timer? _fadeTimer;
    private IMediaPlayerEngine? _nextEngine;

    public CrossfadeOrchestrator(IMemoryMessageBus messageBus, GStreamerPcmBridge bridge)
    {
        _messageBus = messageBus;
        _bridge = bridge;
    }

    public bool IsActive
    {
        get
        {
            lock (_lock)
            {
                return _active;
            }
        }
    }

    public bool HasNext
    {
        get
        {
            lock (_lock)
            {
                return _nextEngine != null;
            }
        }
    }

    public IMediaPlayerEngine? NextEngine
    {
        get
        {
            lock (_lock)
            {
                return _nextEngine;
            }
        }
    }

    public void Dispose()
    {
        Cancel();
        lock (_lock)
        {
            _currentEngine = null;
            _nextEngine = null;
        }
    }

    // Fired synchronously when the fade begins — routing engine updates _activeEngine/track
    public event Action<IMediaPlayerEngine>? FadeStarted;

    // Fired synchronously when the fade completes — routing engine disposes old engine
    public event Action<IMediaPlayerEngine>? FadeCompleted;

    public void SetCurrent(IMediaPlayerEngine engine)
    {
        lock (_lock)
        {
            _currentEngine = engine;
        }
    }

    public void SetNext(IMediaPlayerEngine engine)
    {
        lock (_lock)
        {
            _nextEngine = engine;
        }
    }

    public void ClearNext()
    {
        lock (_lock)
        {
            _nextEngine = null;
        }
    }

    public void Begin(float userVolume, double fadeSeconds)
    {
        IMediaPlayerEngine? next;
        lock (_lock)
        {
            if (_active || _nextEngine == null)
            {
                return;
            }

            _active = true;
            _fadeSeconds = fadeSeconds;
            _fadeStartTime = DateTime.UtcNow;
            next = _nextEngine;
        }

        _bridge.SetFactors(1f, 0f);
        next.Play();

        // Notify routing engine synchronously so _activeEngine is updated before the timer fires
        FadeStarted?.Invoke(next);

        // Notify the rest of the app asynchronously
        _messageBus.Publish(new TransitionStartedEvent(fadeSeconds));

        // A zero-length fade is a gapless instant swap — promote immediately, no ramp timer.
        if (fadeSeconds <= 0)
        {
            Complete();
            return;
        }

        var timer = new Timer(_ => Tick(), null, TimeSpan.Zero, TimeSpan.FromMilliseconds(FadeIntervalMs));
        lock (_lock)
        {
            if (_active)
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
        Timer? timer;

        lock (_lock)
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            timer = _fadeTimer;
            _fadeTimer = null;
        }

        // Dispose outside the lock — Timer.Dispose waits for in-flight callbacks
        // which acquire _lock, causing deadlock if held here.
        timer?.Dispose();
        _bridge.SetFactors(1f, 0f);
    }

    public void ForceComplete()
    {
        Complete();
    }

    private void Tick()
    {
        double elapsed, duration;
        bool active;

        lock (_lock)
        {
            active = _active;
            if (!active)
            {
                return;
            }

            elapsed = (DateTime.UtcNow - _fadeStartTime).TotalSeconds;
            duration = Math.Max(_fadeSeconds, 0.001);
        }

        var progress = Math.Clamp(elapsed / duration, 0.0, 1.0);
        _bridge.SetFactors((float)(1.0 - progress), (float)progress);

        if (progress >= 1.0)
        {
            Complete();
        }
    }

    private void Complete()
    {
        IMediaPlayerEngine? old;
        Timer? timer;

        lock (_lock)
        {
            if (!_active)
            {
                return;
            }

            _active = false;
            timer = _fadeTimer;
            _fadeTimer = null;
            old = _currentEngine;
            _currentEngine = _nextEngine;
            _nextEngine = null;
        }

        // Dispose outside the lock — Timer.Dispose waits for in-flight Tick callbacks
        // which acquire _lock, causing deadlock if held here.
        timer?.Dispose();

        _bridge.PromoteFade();
        _bridge.SetFactors(1f, 0f);

        FadeCompleted?.Invoke(old!);
    }
}