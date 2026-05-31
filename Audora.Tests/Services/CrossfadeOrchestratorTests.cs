using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.Infrastructure.Services;
using NSubstitute;

namespace Audora.Tests.Services;

// Pins the crossfade/transition state machine introduced by the single-transition refactor,
// without a live GStreamer pipeline (IPcmBridge is substituted). The fade>0 ramp runs on a
// Timer, so these tests assert only the synchronous effects and the instant (fade == 0) path.
public class CrossfadeOrchestratorTests
{
    private readonly IPcmBridge _bridge = Substitute.For<IPcmBridge>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IMediaPlayerEngine _current = Substitute.For<IMediaPlayerEngine>();
    private readonly IMediaPlayerEngine _next = Substitute.For<IMediaPlayerEngine>();

    private CrossfadeOrchestrator CreateOrchestrator()
    {
        return new CrossfadeOrchestrator(_bus, _bridge);
    }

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
}