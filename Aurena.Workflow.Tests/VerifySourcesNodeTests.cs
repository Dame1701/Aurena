// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Aurena.Workflow.Execution;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Workflow.Tests;

// The Source step. A workflow's inputs are resolved at submit and read at run, and the library can move
// underneath in between — this is what turns that drift into a clean stop rather than a failure partway
// through the expensive node with half the output already written.
public sealed class VerifySourcesNodeTests : IDisposable
{
    private readonly string _directory;

    public VerifySourcesNodeTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"aurena-verify-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (Exception)
        {
            // Fixture cleanup must not fail the run it was only supporting.
        }
    }

    [Fact]
    public async Task EveryFilePresent_Succeeds()
    {
        var paths = new[]
        {
            CreateFile("01.mp3"),
            CreateFile("02.mp3")
        };

        Assert.Equal(WorkflowOutcome.Succeeded, await RunAsync(paths));
    }

    // Faulted, not Failed: re-running cannot put a deleted file back, so retrying to the ceiling would only
    // delay telling someone. Retry on the row resumes here once they have restored it.
    [Fact]
    public async Task AMissingFile_FaultsRatherThanRetrying()
    {
        var paths = new[]
        {
            CreateFile("01.mp3"),
            Path.Combine(_directory, "gone.mp3")
        };

        Assert.Equal(WorkflowOutcome.Faulted, await RunAsync(paths));
    }

    // The name is what someone needs in order to go and find what moved.
    [Fact]
    public async Task ASingleMissingFile_IsNamedInTheStatus()
    {
        var context = new RecordingContext();
        var paths = new[]
        {
            CreateFile("01.mp3"),
            Path.Combine(_directory, "gone.mp3")
        };

        await RunAsync(paths, context);

        Assert.Contains(context.Messages, m => m is not null && m.Contains("gone.mp3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SeveralMissingFiles_AreCounted()
    {
        var context = new RecordingContext();
        var paths = new[]
        {
            CreateFile("01.mp3"),
            Path.Combine(_directory, "gone.mp3"),
            Path.Combine(_directory, "also-gone.mp3")
        };

        await RunAsync(paths, context);

        Assert.Contains(context.Messages, m => m is not null && m.Contains("2 of 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoFilesAtAll_Succeeds()
        => Assert.Equal(WorkflowOutcome.Succeeded, await RunAsync([]));

    private string CreateFile(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, "audio");
        return path;
    }

    private static async Task<WorkflowOutcome> RunAsync(
        IReadOnlyList<string> paths, RecordingContext? context = null)
    {
        var node = new VerifySourcesNode(NullLogger<VerifySourcesNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new VerifySourcesNodeParameters([.. paths])));

        return await node.StartAsync(context ?? new RecordingContext(), CancellationToken.None);
    }

    private sealed class RecordingContext : IWorkflowNodeContext
    {
        public List<string?> Messages { get; } = [];

        public WorkflowId WorkflowId { get; } = WorkflowId.Generate();

        public void ReportProgress(WorkflowNodeProgress progress) => Messages.Add(progress.Message);
    }
}