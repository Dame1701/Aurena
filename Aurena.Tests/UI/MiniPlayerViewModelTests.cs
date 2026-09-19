// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.UI.Common;
using NSubstitute;

namespace Aurena.Tests.UI;

// The mini player's AI lane is the assistant/MCP surface. It shows only when an assistant plugin contributed
// an agent AND that agent's master switch (Settings → Assistant (MCP)) is on; when the switch is off the lane
// hides so the compact window sizes to the transport alone rather than leaving an empty gap.
public sealed class MiniPlayerViewModelTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();

    [Fact]
    public void AssistantAvailable_IsFalse_WhenNoAgentContributed()
    {
        var vm = CreateViewModel(agent: null);

        Assert.False(vm.AssistantAvailable);
    }

    [Fact]
    public void AssistantAvailable_IsFalse_WhenAgentDisabled()
    {
        var agent = Substitute.For<IAssistantAgent>();
        agent.IsEnabled.Returns(false);

        var vm = CreateViewModel(agent);

        Assert.False(vm.AssistantAvailable);
    }

    [Fact]
    public void AssistantAvailable_IsTrue_WhenAgentEnabled()
    {
        var agent = Substitute.For<IAssistantAgent>();
        agent.IsEnabled.Returns(true);

        var vm = CreateViewModel(agent);

        Assert.True(vm.AssistantAvailable);
    }

    [Fact]
    public void AssistantAvailable_TracksEnabledChanged_AndNotifies()
    {
        // Arrange — a disabled agent, so the lane starts hidden.
        var agent = Substitute.For<IAssistantAgent>();
        agent.IsEnabled.Returns(false);
        var vm = CreateViewModel(agent);
        var notified = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MiniPlayerViewModel.AssistantAvailable))
            {
                notified = true;
            }
        };

        // Act — the master switch is turned on and the agent announces the change.
        agent.IsEnabled.Returns(true);
        agent.EnabledChanged += Raise.Event();

        // Assert — the lane becomes visible and the change was announced to the binding.
        Assert.True(vm.AssistantAvailable);
        Assert.True(notified);
    }

    private MiniPlayerViewModel CreateViewModel(IAssistantAgent? agent)
        => new(CreateTransport(), new ImmediateDispatcher(), _bus, agent);

    private PlayerTransportViewModel CreateTransport()
        => new(
            _bus, _audio, new ImmediateDispatcher(),
            new CrossfadeSettings(),
            new ThemeSettings(),
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new PlaybackWarningViewModel(_bus, new ImmediateDispatcher()),
            new PlayQueueViewModel(_bus, new PlayQueueService(_bus), new ImmediateDispatcher()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(), new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings()));
}