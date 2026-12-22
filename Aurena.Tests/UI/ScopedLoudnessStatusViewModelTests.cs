// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The detail footer's "this collection is being analysed" readout, shared by the album and retro track lists.
// It has to join two things the engine keeps apart: the loudness node's start/finish announcements name the
// collection but carry no progress, while the status stream carries progress but identifies workflows by id
// and knows nothing of collections. So it latches the id from a start that matches what it is watching, then
// follows that id alone.
public sealed class ScopedLoudnessStatusViewModelTests : IDisposable
{
    private const string OpenCollection = "alb-8a1d1a3f-2b6e-4a1f-9f77-1c3a9a4c0e11";
    private static readonly SourceId AlbumSource = (SourceId)new Guid("4acbfecd-1114-4813-afeb-220fc1ab263f");
    private static readonly SourceId RetroSource = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");

    private readonly SyncBus _bus = new();
    private readonly ScopedLoudnessStatusViewModel _vm;

    public ScopedLoudnessStatusViewModelTests()
    {
        _vm = new ScopedLoudnessStatusViewModel(_bus, new ImmediateDispatcher());
        _vm.Watch(AlbumSource, OpenCollection);
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public void Idle_untilARunForTheWatchedCollectionStarts()
    {
        Assert.False(_vm.IsActive);

        Start(OpenCollection);

        Assert.True(_vm.IsActive);
        // A standing line until the first track reports, so the footer never shows an empty caption slot.
        Assert.NotEmpty(_vm.Message);
    }

    [Fact]
    public void FollowsTheLatchedWorkflowsProgress()
    {
        var workflowId = Start(OpenCollection);

        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(workflowId, 0.25, "04.flac", WorkflowStatus.Running)));

        Assert.True(_vm.IsActive);
        Assert.Equal("04.flac", _vm.Message);
        Assert.Equal(0.25, _vm.Progress);
    }

    [Fact]
    public void IgnoresARunForAnotherCollection()
    {
        // Another album analysed from its grid tile must not light this album's footer.
        var otherId = Start("alb-11111111-1111-1111-1111-111111111111");

        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(otherId, 0.5, "99.flac", WorkflowStatus.Running)));

        Assert.False(_vm.IsActive);
        Assert.Empty(_vm.Message);
    }

    [Fact]
    public void IgnoresTheSameKeyFromAnotherPluginsSource()
    {
        // The scope key is opaque and only meaningful within its source, so the source has to match too.
        _bus.PublishSync(new ScopedLoudnessAnalysisStartedEvent(
            RetroSource, OpenCollection, WorkflowId.Generate()));

        Assert.False(_vm.IsActive);
    }

    [Fact]
    public void IgnoresAnotherWorkflowsProgress()
    {
        // The stream carries every workflow in the app — a library scan's progress is not this album's.
        Start(OpenCollection);

        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(WorkflowId.Generate(), 0.9, "someone-elses.flac", WorkflowStatus.Running)));

        Assert.Equal(0, _vm.Progress);
        Assert.NotEqual("someone-elses.flac", _vm.Message);
    }

    [Fact]
    public void ClearsWhenTheRunCompletes()
    {
        var workflowId = Start(OpenCollection);
        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(workflowId, 0.5, "04.flac", WorkflowStatus.Running)));

        _bus.PublishSync(new ScopedLoudnessAnalysisCompletedEvent(AlbumSource, OpenCollection));

        Assert.False(_vm.IsActive);
        Assert.Empty(_vm.Message);
        Assert.Equal(0, _vm.Progress);
    }

    [Fact]
    public void ClearsOnATerminalStatus_soACancelledRunDoesNotStickOn()
    {
        // A cancelled or faulted run announces its start but never its completion, so the status stream's
        // terminal state is the only thing that lets go of it.
        var workflowId = Start(OpenCollection);

        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(workflowId, 0.5, "04.flac", WorkflowStatus.Cancelled)));

        Assert.False(_vm.IsActive);
    }

    [Fact]
    public void WatchingAnotherCollection_DropsTheRunItWasFollowing()
    {
        // The view swapped to a different collection; the previous one's run is no longer on screen.
        var workflowId = Start(OpenCollection);

        _vm.Watch(AlbumSource, "alb-22222222-2222-2222-2222-222222222222");
        _bus.PublishSync(new WorkflowStatusChangedEvent(
            Snapshot(workflowId, 0.75, "07.flac", WorkflowStatus.Running)));

        Assert.False(_vm.IsActive);
    }

    [Fact]
    public void Unwatch_StopsFollowingAnything()
    {
        Start(OpenCollection);

        _vm.Unwatch();

        Assert.False(_vm.IsActive);
    }

    private WorkflowId Start(string scopeKey)
    {
        var workflowId = WorkflowId.Generate();
        _bus.PublishSync(new ScopedLoudnessAnalysisStartedEvent(AlbumSource, scopeKey, workflowId));
        return workflowId;
    }

    private static WorkflowStatusSnapshot Snapshot(
        WorkflowId id, double fraction, string message, WorkflowStatus status) =>
        new(id, "Analyse loudness — Rumours", null, ImmutableArray.Create("analyse-scoped-loudness"),
            0, fraction, 0, 0, message, status, true);
}