// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ReactiveUI;

namespace AudioTransformation.Plugin.Tests;

// The Ripper tab no longer rips — it submits a workflow and projects the engine's advisory progress back onto
// its track rows. These pin that projection: which rows move, how far, and that a bar never walks backwards
// when encode revisits a track the rip already finished. The tab's own dispatcher is synchronous here, so a
// published status is visible immediately.
public sealed class RipProgressProjectionTests : IDisposable
{
    private const string Device = "/dev/sr0";

    private readonly SyncBus _bus = new();
    private readonly IDiscService _discService = Substitute.For<IDiscService>();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly RecordingLogger _logger = new();
    private readonly ICdRipSubmissionService _submissions = Substitute.For<ICdRipSubmissionService>();
    private readonly RipperPluginViewModel _vm;
    private readonly WorkflowId _workflowId = WorkflowId.Generate();

    public RipProgressProjectionTests()
    {
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = "/music"
        };
        var pools = Substitute.For<IMediaPoolService>();
        pools.GetAllAsync().Returns([pool]);

        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac
        };
        var profiles = Substitute.For<IEncodingProfileService>();
        profiles.GetAllAsync().Returns([profile]);

        _discService.LoadDiscAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new Disc
        {
            Title = "Animals",
            Artist = "Pink Floyd",
            Tracks =
            [
                new DiscTrack
                {
                    Number = 1,
                    Title = "Pigs on the Wing"
                },
                new DiscTrack
                {
                    Number = 2,
                    Title = "Dogs"
                }
            ]
        });

        _submissions.SubmitRipAsync(
                Arg.Any<Disc>(), Arg.Any<IReadOnlyList<DiscTrack>>(), Arg.Any<MediaPool>(),
                Arg.Any<EncodingProfileItem>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(_workflowId);

        _vm = new RipperPluginViewModel(
            _discService, _submissions, _engine, profiles, pools, _bus,
            new CdRipperSettings
            {
                Device = Device
            }, new ImmediateDispatcher(), _logger);
    }

    public void Dispose() => _vm.Dispose();

    private async Task StartRipAsync()
    {
        // Activation is what runs InitialiseAsync, which registers the workflow-status subscription.
        _vm.Activator.Activate();
        await ExecuteAsync(_vm.LoadDiscCommand);

        foreach (var track in _vm.Tracks)
        {
            track.IsIncluded = true;
        }

        await ExecuteAsync(_vm.RipSelectedCommand);
    }

    // ReactiveCommand's ICommand.Execute is fire-and-forget; await the underlying observable so the test
    // observes the finished state rather than racing it.
    private static async Task ExecuteAsync(ICommand command)
        => await ((ReactiveCommand<Unit, Unit>)command).Execute().FirstAsync();

    private void PublishStatus(
        string node, int completedItems, double nodeFraction, WorkflowStatus status = WorkflowStatus.Running)
        => _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            _workflowId, "Rip — Animals", null,
            // Album's node names are its internal constants (§17.2 R1); this projection test only needs the
            // logical-name strings the rip workflow carries, so it names them as data.
            [
                "album-db-store", CdRipNode.LogicalName, EncodeNode.LogicalName, "write-tags"
            ],
            node switch
            {
                _ when node == CdRipNode.LogicalName => 1,
                _ when node == EncodeNode.LogicalName => 2,
                _ => 0
            },
            nodeFraction, completedItems, 2, null, status)));

    // Moving a bar nobody can see is the same as not moving it. The row only renders its ProgressBar while
    // ShowProgress holds, so these assert the rows are actually *showing* a bar, not just carrying a number —
    // the rest of this class asserted values alone, which is how a rip that displayed nothing still passed.
    [Fact]
    public async Task SubmittingARip_MakesTheSubmittedRowsShowTheirBars()
    {
        await StartRipAsync();

        Assert.All(_vm.Tracks, t => Assert.True(t.ShowProgress, "a submitted row is not showing its bar"));
    }

    [Fact]
    public async Task RipInProgress_KeepsTheBarsShowingAsProgressArrives()
    {
        await StartRipAsync();

        PublishStatus(CdRipNode.LogicalName, 0, 0.25);

        Assert.True(_vm.Tracks[0].ShowProgress);
    }

    [Fact]
    public async Task CompletedRip_LeavesTheBarsShowingAtFull()
    {
        await StartRipAsync();

        PublishStatus(EncodeNode.LogicalName, 2, 1.0, WorkflowStatus.Completed);

        Assert.All(_vm.Tracks, t => Assert.True(t.ShowProgress));
        Assert.All(_vm.Tracks, t => Assert.Equal(100, t.Progress));
    }

    [Fact]
    public async Task RipNode_HalfwayThroughTheFirstTrack_MovesOnlyThatRow_WithinItsFirstHalf()
    {
        await StartRipAsync();

        // cd-rip reports (0 + 0.5) / 2 = 0.25 overall with 0 items complete.
        PublishStatus(CdRipNode.LogicalName, 0, 0.25);

        Assert.Equal(25, _vm.Tracks[0].Progress); // rip owns 0–50%, so half of track 1 = 25%
        Assert.Equal(0, _vm.Tracks[1].Progress);
    }

    [Fact]
    public async Task RipNode_FirstTrackDone_LeavesItAtTheHalfwayMark()
    {
        await StartRipAsync();

        PublishStatus(CdRipNode.LogicalName, 1, 0.5);

        // Ripped but not yet encoded — the bar stops at the handover point, as it always did.
        Assert.Equal(50, _vm.Tracks[0].Progress);
        Assert.Equal(0, _vm.Tracks[1].Progress);
    }

    [Fact]
    public async Task EncodeNode_CompletingATrack_FillsItsBar()
    {
        await StartRipAsync();
        PublishStatus(CdRipNode.LogicalName, 2, 1.0);

        PublishStatus(EncodeNode.LogicalName, 1, 0.5);

        Assert.Equal(100, _vm.Tracks[0].Progress);
        Assert.Equal(50, _vm.Tracks[1].Progress); // ripped, awaiting encode
    }

    [Fact]
    public async Task EncodeNode_DoesNotWalkAFinishedBarBackwards()
    {
        await StartRipAsync();
        PublishStatus(CdRipNode.LogicalName, 2, 1.0);
        PublishStatus(EncodeNode.LogicalName, 2, 1.0);

        // A late/duplicate tick from the earlier node must not undo finished work.
        PublishStatus(CdRipNode.LogicalName, 0, 0);

        Assert.Equal(100, _vm.Tracks[0].Progress);
        Assert.Equal(100, _vm.Tracks[1].Progress);
    }

    [Fact]
    public async Task Completion_MarksEveryTrackDone_AndReleasesTheTab()
    {
        await StartRipAsync();
        Assert.Equal(RipperState.Ripping, _vm.State);

        PublishStatus(EncodeNode.LogicalName, 2, 1.0, WorkflowStatus.Completed);

        Assert.All(_vm.Tracks, t => Assert.True(t.IsComplete));
        Assert.All(_vm.Tracks, t => Assert.Equal(100, t.Progress));
        Assert.Equal(RipperState.DiscLoaded, _vm.State);
        Assert.All(_vm.Tracks, t => Assert.True(t.IsEditable));
    }

    [Fact]
    public async Task Fault_FlagsTheRows_AndDoesNotClaimSuccess()
    {
        await StartRipAsync();

        PublishStatus(EncodeNode.LogicalName, 1, 0.5, WorkflowStatus.Faulted);

        Assert.All(_vm.Tracks, t => Assert.True(t.HasError));
        Assert.All(_vm.Tracks, t => Assert.False(t.IsComplete));
        Assert.Equal(RipperState.DiscLoaded, _vm.State);
    }

    [Fact]
    public async Task AnotherWorkflowsStatus_IsIgnored()
    {
        await StartRipAsync();

        _bus.Publish(new WorkflowStatusChangedEvent(new WorkflowStatusSnapshot(
            WorkflowId.Generate(), "Copy — something else", null, [FileCopyNodeParameters.NodeName],
            0, 1.0, 5, 5, null, WorkflowStatus.Completed)));

        Assert.All(_vm.Tracks, t => Assert.False(t.IsComplete));
        Assert.Equal(RipperState.Ripping, _vm.State); // still ours, still running
    }

    [Fact]
    public async Task Cancel_AsksTheEngineToCancelThisWorkflow()
    {
        await StartRipAsync();

        _vm.CancelRipCommand.Execute(null);

        await _engine.Received(1).CancelAsync(_workflowId, Arg.Any<CancellationToken>());
    }

    // Cancel is fire-and-forget from a synchronous command, so a fault from the engine's cancel must be logged
    // rather than vanishing as an unobserved-task exception.
    [Fact]
    public async Task Cancel_WhenTheEngineCancelFaults_LogsInsteadOfSwallowing()
    {
        _engine.CancelAsync(Arg.Any<WorkflowId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("cancel blew up")));
        await StartRipAsync();

        _vm.CancelRipCommand.Execute(null);

        // Fire-and-forget: give the wrapped continuation a moment to observe and record the fault.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (_logger.Entries.All(e => e.Level != LogLevel.Error) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        var entry = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    private sealed class RecordingLogger : ILogger<RipperPluginViewModel>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}