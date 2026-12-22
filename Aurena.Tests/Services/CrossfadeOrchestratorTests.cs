// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Audio;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using NSubstitute;

namespace Aurena.Tests.Services;

// Pins the crossfade/transition state machine introduced by the single-transition refactor,
// without a live GStreamer pipeline (IPcmBridge is substituted). The fade>0 ramp runs on a
// Timer, so these tests assert only the synchronous effects and the instant (fade == 0) path.
public class CrossfadeOrchestratorTests
{

    private const int ThreadCount = 8;
    private const int IterationsPerThread = 500;
    private readonly IPcmBridge _bridge = Substitute.For<IPcmBridge>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IMediaPlayerEngine _current = Substitute.For<IMediaPlayerEngine>();
    private readonly IMediaPlayerEngine _next = Substitute.For<IMediaPlayerEngine>();

    private CrossfadeOrchestrator CreateOrchestrator()
        => new(_bus, _bridge);

    [Fact]
    public void Begin_WithNoNextEngine_DoesNothing()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        var fadeStarted = false;
        orchestrator.FadeStarted += _ => fadeStarted = true;

        // Act
        orchestrator.Begin(1f, 0);

        // Assert
        Assert.False(orchestrator.IsActive);
        Assert.False(fadeStarted);
        _bridge.DidNotReceive().SetFactors(Arg.Any<float>(), Arg.Any<float>());
        _bus.DidNotReceive().Publish(Arg.Any<TransitionStartedEvent>());
    }

    [Fact]
    public void Begin_WithZeroFade_PromotesImmediately()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        orchestrator.SetCurrent(_current);
        orchestrator.SetNext(_next);
        IMediaPlayerEngine? fadeStartedWith = null;
        IMediaPlayerEngine? fadeCompletedWith = null;
        orchestrator.FadeStarted += e => fadeStartedWith = e;
        orchestrator.FadeCompleted += e => fadeCompletedWith = e;

        // Act
        orchestrator.Begin(1f, 0);

        // Assert
        Assert.Same(_next, fadeStartedWith);
        _next.Received().Play();
        _bus.Received().Publish(Arg.Is<TransitionStartedEvent>(e => e.FadeSeconds == 0));
        _bridge.Received().PromoteFade();
        Assert.Same(_current, fadeCompletedWith);
        Assert.False(orchestrator.IsActive);
    }

    [Fact]
    public void Begin_WithPositiveFade_StartsRampButDoesNotCompleteImmediately()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        orchestrator.SetCurrent(_current);
        orchestrator.SetNext(_next);
        var fadeStarted = false;
        var fadeCompleted = false;
        orchestrator.FadeStarted += _ => fadeStarted = true;
        orchestrator.FadeCompleted += _ => fadeCompleted = true;

        // Act
        orchestrator.Begin(1f, 2.0);

        // Assert
        Assert.True(fadeStarted);
        _next.Received().Play();
        _bus.Received().Publish(Arg.Is<TransitionStartedEvent>(e => e.FadeSeconds == 2.0));
        Assert.True(orchestrator.IsActive);
        Assert.False(fadeCompleted);
        _bridge.DidNotReceive().PromoteFade();

        // Cleanup — stop the ramp timer.
        orchestrator.Dispose();
    }

    [Fact]
    public void Begin_WhenAlreadyActive_SecondCallIsNoOp()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        orchestrator.SetCurrent(_current);
        orchestrator.SetNext(_next);
        orchestrator.Begin(1f, 2.0);

        // Act
        orchestrator.Begin(1f, 2.0);

        // Assert — the next engine was only started once.
        _next.Received(1).Play();

        // Cleanup
        orchestrator.Dispose();
    }

    [Fact]
    public void ForceComplete_AfterPositiveFade_PromotesAndFiresCompleted()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        orchestrator.SetCurrent(_current);
        orchestrator.SetNext(_next);
        var fadeCompleted = false;
        orchestrator.FadeCompleted += _ => fadeCompleted = true;
        orchestrator.Begin(1f, 2.0);

        // Act
        orchestrator.ForceComplete();

        // Assert
        _bridge.Received().PromoteFade();
        Assert.True(fadeCompleted);
        Assert.False(orchestrator.IsActive);
    }

    [Fact]
    public void Cancel_AfterBegin_ResetsActiveAndMixFactors()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();
        orchestrator.SetCurrent(_current);
        orchestrator.SetNext(_next);
        orchestrator.Begin(1f, 2.0);
        _bridge.ClearReceivedCalls();

        // Act
        orchestrator.Cancel();

        // Assert
        Assert.False(orchestrator.IsActive);
        _bridge.Received().SetFactors(1f, 0f);
    }

    [Fact]
    public void SetNext_ThenClearNext_TogglesHasNextState()
    {
        // Arrange
        var orchestrator = CreateOrchestrator();

        // Act & Assert
        Assert.False(orchestrator.HasNext);
        Assert.Null(orchestrator.NextEngine);

        orchestrator.SetNext(_next);
        Assert.True(orchestrator.HasNext);
        Assert.Same(_next, orchestrator.NextEngine);

        orchestrator.ClearNext();
        Assert.False(orchestrator.HasNext);
        Assert.Null(orchestrator.NextEngine);
    }

    [Fact]
    public async Task ConcurrentBeginCancelComplete_NeverThrows_AndEndsInactive()
    {
        // Arrange — hand-rolled thread-safe fakes (NSubstitute is not safe under concurrent
        // invocation). The positive-fade Begin arms a real Timer, so this drives the
        // dispose-the-timer-outside-the-lock path that guards against a Cancel/Tick deadlock.
        var orchestrator = new CrossfadeOrchestrator(new NoOpBus(), new FakeBridge());
        orchestrator.SetCurrent(new FakeEngine());
        var failures = new ConcurrentQueue<Exception>();

        // Act — many threads churn the transition state machine at once.
        var workers = Enumerable.Range(0, ThreadCount).Select(_ => Task.Run(() =>
        {
            try
            {
                for (var i = 0; i < IterationsPerThread; i++)
                {
                    orchestrator.SetNext(new FakeEngine());
                    orchestrator.Begin(1f, 0.05);
                    if (i % 2 == 0)
                    {
                        orchestrator.Cancel();
                    }
                    else
                    {
                        orchestrator.ForceComplete();
                    }

                    orchestrator.ClearNext();
                }
            }
            catch (Exception ex)
            {
                failures.Enqueue(ex);
            }
        })).ToArray();
        await Task.WhenAll(workers);

        // Assert — no thread observed an exception or deadlock, and a final cancel settles the machine.
        Assert.Empty(failures);
        orchestrator.Cancel();
        Assert.False(orchestrator.IsActive);

        // Cleanup
        orchestrator.Dispose();
    }

    private sealed class NoOpBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
            => new Noop();

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
            => new Noop();

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }

        private sealed class Noop : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private sealed class FakeBridge : IPcmBridge
    {
        public float Volume { get; set; } = 1f;

        public float LoudnessGain { get; set; } = 1f;

        public void SetPrimary(IPcmSampleProvider? provider)
        {
        }

        public void SetFade(IPcmSampleProvider? provider)
        {
        }

        public void ClearFade()
        {
        }

        public void Play()
        {
        }

        public void Pause()
        {
        }

        public void Flush()
        {
        }

        public void PrepareSeek()
        {
        }

        public void NotifySeek()
        {
        }

        public void SetFactors(float primary, float fade)
        {
        }

        public void PromoteFade()
        {
        }

        public void SetOutputDevice(string? deviceName)
        {
        }
    }

#pragma warning disable CS0067 // events satisfy the interface but are never raised by this fake
    private sealed class FakeEngine : IMediaPlayerEngine
    {
        public PlayerState State => PlayerState.Playing;
        public float Position { get; set; }
        public float Volume { get; set; } = 1f;
        public bool IsMuted { get; set; }

        public event EventHandler<TrackId>? PlaybackFinished;
        public event EventHandler<PlayerState>? StateChanged;
        public event EventHandler<(float Position, TimeSpan Duration)>? PositionChanged;

        public void Load(ITrack track)
        {
        }

        public void Play()
        {
        }

        public void Pause()
        {
        }

        public void Stop()
        {
        }

        public void PreloadNextTrack(ITrack? track)
        {
        }

        public void CommitCrossfade()
        {
        }
    }
#pragma warning restore CS0067
}