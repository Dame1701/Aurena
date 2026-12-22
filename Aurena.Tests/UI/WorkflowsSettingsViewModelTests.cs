// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Hosts.Workflows;

namespace Aurena.Tests.UI;

// The Workflows settings section edits one number, but it is a number that deletes records — so it is clamped
// rather than trusted, and the applied (clamped) value is what gets published. The section auto-saves: editing
// the limit persists on change, with no Apply button.
public sealed class WorkflowsSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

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
    public void EditingTheLimit_PersistsImmediately()
    {
        var vm = CreateViewModel(new WorkflowsSettings());

        vm.MaxRecent = 75;

        Assert.Equal(75, _bus.Published.OfType<WorkflowsSettingsChangedEvent>().Last().MaxRecent);
    }

    // Typed straight into the spinner, a silly value must not silently do nothing — nor be honoured.
    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void EditingAValueBelowTheFloor_ClampsUpAndPersistsWhatWasApplied(int typed)
    {
        var vm = CreateViewModel(new WorkflowsSettings());

        vm.MaxRecent = typed;

        Assert.Equal(WorkflowsSettings.MinimumRecent, _bus.Published.OfType<WorkflowsSettingsChangedEvent>().Last().MaxRecent);
        Assert.Equal(WorkflowsSettings.MinimumRecent, vm.MaxRecent);
    }

    [Fact]
    public void EditingAValueAboveTheCeiling_ClampsDown()
    {
        var vm = CreateViewModel(new WorkflowsSettings());

        vm.MaxRecent = WorkflowsSettings.MaximumRecent + 1000;

        Assert.Equal(WorkflowsSettings.MaximumRecent, _bus.Published.OfType<WorkflowsSettingsChangedEvent>().Last().MaxRecent);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new WorkflowsSettings
        {
            MaxRecent = 42
        });

        Assert.Empty(_bus.Published);
    }

    private WorkflowsSettingsViewModel CreateViewModel(WorkflowsSettings settings) => new(_bus, settings);
}