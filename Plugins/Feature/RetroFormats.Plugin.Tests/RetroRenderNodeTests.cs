// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Workflow;

namespace RetroFormats.Plugin.Tests;

// RetroRenderNode drives IRetroRenderer once per tune to produce the scratch WAVs the encode node then reads.
// These pin the orchestration — skip finished WAVs, atomic publish, fault on an unknown length or a vanished
// source, rollback cleanup — against a substituted renderer, so they synthesise no audio. The real rendering
// path is covered by RetroRendererTests, which is opt-in against a real tune.
//
// The property that matters most here is subsongs: a retro collection keys tracks on
// (MediaPoolId, FilePath, SubsongIndex), so one .sid backs many track rows. That is precisely what
// WorkflowFileMapping cannot express and why this node carries its own parameter shape.
public sealed class RetroRenderNodeTests : IDisposable
{
    private readonly IRetroRenderer _renderer = Substitute.For<IRetroRenderer>();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-retro-node-{Guid.NewGuid():N}");

    public RetroRenderNodeTests()
    {
        Directory.CreateDirectory(_root);

        // The substituted renderer "produces" the WAV it was asked for, so the node's atomic rename succeeds.
        _renderer.When(r => r.RenderAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TimeSpan>(),
                Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>()))
            .Do(ci => File.WriteAllText(ci.ArgAt<string>(3), "wav"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task StartAsync_RendersEachTune_ToItsWav_AndSucceeds()
    {
        var one = Request("commando.sid", 0);
        var two = Request("monty.mod", 0);

        var outcome = await Run(one, two);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(File.Exists(one.DestinationWavPath));
        Assert.True(File.Exists(two.DestinationWavPath));

        // Published atomically — the .part temp is consumed by the rename, never left behind.
        Assert.False(File.Exists(one.DestinationWavPath + WorkflowPartFile.Suffix));
    }

    [Fact]
    public async Task EachSubsongOfOneFile_RendersToItsOwnWav()
    {
        // The whole reason this node cannot reuse WorkflowFileMapping: two rows, one source file, and the
        // subsong is the only thing distinguishing them. A source→destination pair would render the same
        // subsong twice under two names.
        var first = Request("commando.sid", 0);
        var second = Request("commando.sid", 3);

        var outcome = await Run(first, second);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.NotEqual(first.DestinationWavPath, second.DestinationWavPath);
        Assert.True(File.Exists(first.DestinationWavPath));
        Assert.True(File.Exists(second.DestinationWavPath));

        await _renderer.Received(1).RenderAsync(first.SourcePath, 0, Arg.Any<TimeSpan>(),
            Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>());
        await _renderer.Received(1).RenderAsync(second.SourcePath, 3, Arg.Any<TimeSpan>(),
            Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AWavThatAlreadyExists_IsNotRenderedAgain()
    {
        var done = Request("commando.sid", 0);
        Directory.CreateDirectory(Path.GetDirectoryName(done.DestinationWavPath)!);
        await File.WriteAllTextAsync(done.DestinationWavPath, "already rendered");

        var outcome = await Run(done);

        // Idempotent re-run: an existing destination is whole (the atomic publish guarantees it), so a
        // recovered workflow must not spend minutes re-synthesising what it already has.
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("already rendered", await File.ReadAllTextAsync(done.DestinationWavPath));
        await _renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task ATuneRendersIntoAPartFile_SoACrashNeverLeavesATruncatedWav()
    {
        var request = Request("commando.sid", 0);
        string? renderedTo = null;
        _renderer.When(r => r.RenderAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TimeSpan>(),
                Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>()))
            .Do(ci =>
            {
                renderedTo = ci.ArgAt<string>(3);
                File.WriteAllText(renderedTo, "wav");
            });

        await Run(request);

        Assert.Equal(request.DestinationWavPath + WorkflowPartFile.Suffix, renderedTo);
    }

    [Fact]
    public async Task ATuneWhoseLengthIsUnknown_Faults()
    {
        // The submit gate already refuses this, but a recovered or retried workflow can reach the node after
        // the DB changed underneath it. Rendering an arbitrary length would produce a silently wrong file.
        var request = Request("commando.sid", 0) with
        {
            Duration = TimeSpan.Zero
        };

        var outcome = await Run(request);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
        Assert.False(File.Exists(request.DestinationWavPath));
        await _renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task ASourceThatHasVanishedSinceSubmit_Faults()
    {
        var request = Request("commando.sid", 0) with
        {
            SourcePath = Path.Combine(_root, "gone.sid")
        };

        var outcome = await Run(request);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
        Assert.False(File.Exists(request.DestinationWavPath));
    }

    [Fact]
    public async Task TunesAreRendered_Concurrently_NotOneAfterAnother()
    {
        // Each render parks until a second one has joined it. A node rendering one tune at a time can never
        // get two in flight, so it would sit here until the timeout — this only goes green if they overlap.
        // The lane count is pinned to two: left at its default (half the logical processors) a 3-core CI
        // runner gets one lane, and the node is then correct to render one tune at a time.
        using var bothArrived = new CountdownEvent(2);

        _renderer.When(r => r.RenderAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TimeSpan>(),
                Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>()))
            .Do(_ =>
            {
                bothArrived.Signal();
                Assert.True(
                    bothArrived.Wait(TimeSpan.FromSeconds(10)),
                    "the two tunes never rendered at the same time");
            });

        var outcome = await Run(Request("commando.sid", 0), Request("monty.mod", 0));

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
    }

    [Fact]
    public async Task OneUnrenderableTune_FaultsTheNode_WithOthersAlongsideIt()
    {
        // The fault now has to travel out of a parallel loop and be told apart from a cancellation, so the
        // single-item fault tests above no longer cover the path a real collection takes.
        var first = Request("commando.sid", 0);
        var unrenderable = Request("monty.mod", 0) with
        {
            Duration = TimeSpan.Zero
        };
        var third = Request("commando.sid", 1);

        var outcome = await Run(first, unrenderable, third);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
        Assert.False(File.Exists(unrenderable.DestinationWavPath));
    }

    [Fact]
    public async Task ACancellationTheCallerAskedFor_Propagates_RatherThanReportingAFault()
    {
        // A faulting item cancels its siblings, so the node has to tell its own cancellation apart from the
        // caller's. Cancelling is not faulting: reporting Faulted here would leave a cancelled workflow
        // looking like a broken one.
        using var cancellation = new CancellationTokenSource();

        _renderer.When(r => r.RenderAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TimeSpan>(),
                Arg.Any<string>(), Arg.Any<IProgress<double>>(), Arg.Any<CancellationToken>()))
            .Do(_ => cancellation.Cancel());

        var node = CreateBoundNode(Request("commando.sid", 0), Request("monty.mod", 0));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => node.StartAsync(new NoopContext(), cancellation.Token));
    }

    [Fact]
    public async Task Rollback_DeletesTheScratchWavsAndAnyPartFile()
    {
        var one = Request("commando.sid", 0);
        var two = Request("commando.sid", 1);
        await Run(one, two);
        await File.WriteAllTextAsync(two.DestinationWavPath + WorkflowPartFile.Suffix, "interrupted");

        await CreateBoundNode(one, two).RollbackAsync(new NoopContext(), CancellationToken.None);

        // A faulted workflow will never consume these, and they are uncompressed audio on what is often a
        // tmpfs — leaving them behind silently costs the user the space.
        Assert.False(File.Exists(one.DestinationWavPath));
        Assert.False(File.Exists(two.DestinationWavPath));
        Assert.False(File.Exists(two.DestinationWavPath + WorkflowPartFile.Suffix));
    }

    private Task<WorkflowOutcome> Run(params RetroRenderRequest[] items) =>
        CreateBoundNode(items).StartAsync(new NoopContext(), CancellationToken.None);

    private RetroRenderNode CreateBoundNode(params RetroRenderRequest[] items)
    {
        var node = new RetroRenderNode(_renderer, NullLogger<RetroRenderNode>.Instance) { MaxConcurrentRenders = 2 };
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new RetroRenderNodeParameters([..items])));
        return node;
    }

    // A real source file on disk, since the node checks the source still exists before rendering.
    private RetroRenderRequest Request(string fileName, int subsong)
    {
        var sourcePath = Path.Combine(_root, "tunes", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
        if (!File.Exists(sourcePath))
        {
            File.WriteAllText(sourcePath, "tune");
        }

        return new RetroRenderRequest(
            sourcePath,
            subsong,
            TimeSpan.FromSeconds(90),
            Path.Combine(_root, "wav", $"{Path.GetFileNameWithoutExtension(fileName)}-{subsong}.wav"));
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId { get; } = WorkflowId.Generate();

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }
}