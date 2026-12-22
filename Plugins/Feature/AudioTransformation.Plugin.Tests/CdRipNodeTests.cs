// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// CdRipNode lifts CD tracks to raw temp WAVs, one at a time, via IDiscService. These pin the orchestration
// (re-read the TOC, skip finished WAVs, atomic publish, fault on a missing disc/track, rollback cleanup)
// against a substituted disc service, so they run with no drive attached. The real-drive path is covered
// separately by RealDiscRipTests, which is opt-in.
public sealed class CdRipNodeTests : IDisposable
{
    private const string Device = "/dev/sr0";

    private readonly IDiscService _discService = Substitute.For<IDiscService>();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-cdrip-{Guid.NewGuid():N}");

    public CdRipNodeTests()
    {
        Directory.CreateDirectory(_root);
        SetDiscTracks(1, 2);
        // The substituted drive "produces" the WAV it was asked for, so the node's atomic rename succeeds.
        _discService.When(d => d.RipTrackToWavAsync(Arg.Any<DiscTrack>(), Arg.Any<string>(), Arg.Any<string>(),
                Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>()))
            .Do(ci => File.WriteAllText(ci.ArgAt<string>(2), "wav"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    private void SetDiscTracks(params int[] numbers)
    {
        var disc = new Disc
        {
            Tracks =
            [
                .. numbers.Select(n => new DiscTrack
                {
                    Number = n,
                    Title = $"Track {n}"
                })
            ]
        };
        _discService.LoadDiscAsync(Device, Arg.Any<CancellationToken>()).Returns(disc);
    }

    private CdRipNode CreateBoundNode(params CdRipTrackRequest[] tracks)
    {
        var node = new CdRipNode(_discService, NullLogger<CdRipNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new CdRipNodeParameters(Device, [.. tracks])));
        return node;
    }

    private CdRipTrackRequest Request(int number) =>
        new(number, Path.Combine(_root, "wav", $"{number:D2}.wav"));

    [Fact]
    public async Task StartAsync_RipsEachRequestedTrack_ToItsWav_AndSucceeds()
    {
        var one = Request(1);
        var two = Request(2);

        var outcome = await CreateBoundNode(one, two).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(File.Exists(one.DestinationWavPath));
        Assert.True(File.Exists(two.DestinationWavPath));
        // Published atomically — the .part temp is consumed by the rename, never left behind.
        Assert.False(File.Exists(one.DestinationWavPath + WorkflowPartFile.Suffix));
    }

    [Fact]
    public async Task StartAsync_SkipsWavsThatAlreadyExist()
    {
        var one = Request(1);
        Directory.CreateDirectory(Path.GetDirectoryName(one.DestinationWavPath)!);
        File.WriteAllText(one.DestinationWavPath, "already ripped");

        await CreateBoundNode(one).StartAsync(new NoopContext(), CancellationToken.None);

        await _discService.DidNotReceive().RipTrackToWavAsync(Arg.Any<DiscTrack>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_RipsOnlyTheRemainingTracks_WhenResumed()
    {
        var one = Request(1);
        var two = Request(2);
        Directory.CreateDirectory(Path.GetDirectoryName(one.DestinationWavPath)!);
        File.WriteAllText(one.DestinationWavPath, "ripped before the crash");

        var outcome = await CreateBoundNode(one, two).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        await _discService.Received(1).RipTrackToWavAsync(
            Arg.Is<DiscTrack>(t => t.Number == 2), Device, Arg.Any<string>(),
            Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_NoDiscInDrive_Faults()
    {
        _discService.LoadDiscAsync(Device, Arg.Any<CancellationToken>()).Returns((Disc?)null);

        var outcome = await CreateBoundNode(Request(1)).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
    }

    [Fact]
    public async Task StartAsync_RequestedTrackNotOnDisc_Faults()
    {
        SetDiscTracks(1); // the disc was swapped — track 2 is no longer there

        var outcome = await CreateBoundNode(Request(2)).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
    }

    [Fact]
    public async Task RollbackAsync_DeletesTheTempWavs()
    {
        var one = Request(1);
        await CreateBoundNode(one).StartAsync(new NoopContext(), CancellationToken.None);
        Assert.True(File.Exists(one.DestinationWavPath));

        await CreateBoundNode(one).RollbackAsync(new NoopContext(), CancellationToken.None);

        Assert.False(File.Exists(one.DestinationWavPath));
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }
}