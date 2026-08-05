// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using Aurena.Hosts.Workflows;

namespace Aurena.Tests.UI;

// The Workflows settings section edits one number, but it is a number that deletes records — so it is clamped
// rather than trusted, and the applied value is what gets published, not what was typed.
public sealed class WorkflowsSettingsViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly List<WorkflowsSettingsChangedEvent> _published = [];

    public WorkflowsSettingsViewModelTests()
    {
        _bus.Subscribe<WorkflowsSettingsChangedEvent>(_published.Add);
    }

    [Fact]
    public void TheEditorOpensOnTheStoredValue()
    {
        var vm = CreateViewModel(new WorkflowsSettings
        {
            MaxRecent = 42
        });

        Assert.Equal(42, vm.MaxRecent);
    }

    [Fact]
    public async Task Applying_PublishesTheNewLimit()
    {
        var vm = CreateViewModel(new WorkflowsSettings());
        vm.MaxRecent = 75;

        await vm.ApplyCommand.Execute().FirstAsync();

        Assert.Equal(75, Assert.Single(_published).MaxRecent);
    }

    // Typed straight into the spinner, a silly value must not silently do nothing — nor be honoured.
    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task ApplyingAValueBelowTheFloor_ClampsUpAndPublishesWhatWasApplied(int typed)
    {
        var vm = CreateViewModel(new WorkflowsSettings());
        vm.MaxRecent = typed;

        await vm.ApplyCommand.Execute().FirstAsync();

        Assert.Equal(WorkflowsSettings.MinimumRecent, Assert.Single(_published).MaxRecent);
        Assert.Equal(WorkflowsSettings.MinimumRecent, vm.MaxRecent);
    }

    [Fact]
    public async Task ApplyingAValueAboveTheCeiling_ClampsDown()
    {
        var vm = CreateViewModel(new WorkflowsSettings());
        vm.MaxRecent = WorkflowsSettings.MaximumRecent + 1000;

        await vm.ApplyCommand.Execute().FirstAsync();

        Assert.Equal(WorkflowsSettings.MaximumRecent, Assert.Single(_published).MaxRecent);
    }

    private WorkflowsSettingsViewModel CreateViewModel(WorkflowsSettings settings) => new(_bus, settings);
}