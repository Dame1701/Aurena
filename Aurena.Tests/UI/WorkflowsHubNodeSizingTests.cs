// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using Aurena.Hosts.Workflows;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.UI;

// The footer's node-sizing toggle switches the diagram between filling the row and fixed-width cards. It is a
// persisted display preference: the VM seeds from the stored setting, flips on command, keeps the setting
// singleton in step (so the next launch reads the new value), and publishes the change so it reaches the
// database. The glyph reflects the current mode so the button reads as a state, not just an action.
public sealed class WorkflowsHubNodeSizingTests
{
    private readonly SyncBus _bus = new();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();

    [Fact]
    public void NodesFillRow_SeedsFromTheStoredSetting()
    {
        Assert.False(CreateHub(nodesFillRow: false).NodesFillRow);
        Assert.True(CreateHub(nodesFillRow: true).NodesFillRow);
    }

    [Fact]
    public async Task Toggle_FlipsTheMode()
    {
        var hub = CreateHub(nodesFillRow: true);

        await hub.ToggleNodeSizingCommand.Execute().FirstAsync();

        Assert.False(hub.NodesFillRow);

        await hub.ToggleNodeSizingCommand.Execute().FirstAsync();

        Assert.True(hub.NodesFillRow);
    }

    [Fact]
    public async Task Toggle_UpdatesTheSettingSingleton_SoTheChoiceSurvivesRestart()
    {
        var settings = new WorkflowsSettings
        {
            NodesFillRow = true
        };
        var hub = CreateHub(settings);

        await hub.ToggleNodeSizingCommand.Execute().FirstAsync();

        Assert.False(settings.NodesFillRow);
    }

    [Fact]
    public async Task Toggle_PublishesThePreference_ForPersistence()
    {
        var hub = CreateHub(nodesFillRow: true);
        WorkflowsDisplaySettingsChangedEvent? published = null;
        _bus.Subscribe<WorkflowsDisplaySettingsChangedEvent>(e => published = e);

        await hub.ToggleNodeSizingCommand.Execute().FirstAsync();

        Assert.NotNull(published);
        Assert.False(published!.NodesFillRow);
    }

    [Fact]
    public async Task Toggle_MovesTheGlyphToItsOtherState()
    {
        var hub = CreateHub(nodesFillRow: true);
        var filling = hub.NodeSizingIcon;

        await hub.ToggleNodeSizingCommand.Execute().FirstAsync();

        Assert.NotEqual(filling, hub.NodeSizingIcon);
    }

    private WorkflowsHubViewModel CreateHub(bool nodesFillRow) =>
        CreateHub(new WorkflowsSettings
        {
            NodesFillRow = nodesFillRow
        });

    private WorkflowsHubViewModel CreateHub(WorkflowsSettings settings)
    {
        var registry = Substitute.For<IWorkflowNodeRegistry>();
        return new WorkflowsHubViewModel(
            _bus, _engine, registry, settings,
            new ImmediateDispatcher(), NullLogger<WorkflowsHubViewModel>.Instance);
    }
}