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

public sealed class FileCopyNodeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-copy-{Guid.NewGuid():N}");

    public FileCopyNodeTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // A fast-path node (default 64 MiB threshold → small test files use whole-file copy).
    private static FileCopyNode CreateNode(params WorkflowFileMapping[] mappings)
        => Build(new WorkflowEngineOptions(), mappings);

    // A node forced onto the resumable streamed path (threshold 0 → every file streams).
    private static FileCopyNode CreateStreamingNode(params WorkflowFileMapping[] mappings)
        => Build(new WorkflowEngineOptions
        {
            ResumableCopyThreshold = 0
        }, mappings);

    private static FileCopyNode Build(WorkflowEngineOptions options, WorkflowFileMapping[] mappings)
    {
        var node = new FileCopyNode([new FakeProvider(mappings)], options, NullLogger<FileCopyNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new FileCopyNodeParameters("test", "{}")));
        return node;
    }

    private string WriteFile(string relative, string content)
        => WriteAbsolute(Path.Combine(_root, relative), content);

    private static string WriteAbsolute(string absolute, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllText(absolute, content);
        return absolute;
    }

    [Fact]
    public async Task StartAsync_CopiesEveryMapping_AndSucceeds()
    {
        var one = WriteFile("src/01.flac", "one");
        var two = WriteFile("src/sub/02.flac", "two");
        var destOne = Path.Combine(_root, "dst", "01.flac");
        var destTwo = Path.Combine(_root, "dst", "sub", "02.flac");

        var outcome = await CreateNode(
                new WorkflowFileMapping(one, destOne), new WorkflowFileMapping(two, destTwo))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("one", File.ReadAllText(destOne));
        Assert.Equal("two", File.ReadAllText(destTwo));
    }

    [Fact]
    public async Task StartAsync_SkipsFilesAlreadyPresentAndVerified_OnReRun()
    {
        var source = WriteFile("src/01.flac", "hello");
        var dest = Path.Combine(_root, "dst", "01.flac");
        var node = CreateNode(new WorkflowFileMapping(source, dest));

        await node.StartAsync(new NoopContext(), CancellationToken.None);
        var firstWrite = File.GetLastWriteTimeUtc(dest);
        await Task.Delay(20);

        // A re-run (retry / crash-recovery) must resume, not re-copy the already-present file.
        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal(firstWrite, File.GetLastWriteTimeUtc(dest));
    }

    [Fact]
    public async Task StartAsync_ReplacesAPartialDestination()
    {
        var source = WriteFile("src/01.flac", "complete");
        var dest = WriteFile("dst/01.flac", "partial"); // different length → treated as partial

        var outcome = await CreateNode(new WorkflowFileMapping(source, dest))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("complete", File.ReadAllText(dest));
    }

    [Fact]
    public async Task StartAsync_UnknownDescriptorProvider_Faults()
    {
        var node = new FileCopyNode([], new WorkflowEngineOptions(), NullLogger<FileCopyNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new FileCopyNodeParameters("missing", "{}")));

        Assert.Equal(WorkflowOutcome.Faulted, await node.StartAsync(new NoopContext(), CancellationToken.None));
    }

    [Fact]
    public async Task StreamedCopy_CopiesWholeFile_WhenNoPartialExists()
    {
        var source = WriteFile("src/big.bin", "streamed-content");
        var dest = Path.Combine(_root, "dst", "big.bin");

        var outcome = await CreateStreamingNode(new WorkflowFileMapping(source, dest))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("streamed-content", File.ReadAllText(dest));
        Assert.False(File.Exists(dest + WorkflowPartFile.Suffix)); // temp consumed by the atomic publish
    }

    [Fact]
    public async Task StreamedCopy_ResumesFromAMatchingPartial()
    {
        var source = WriteFile("src/big.bin", "hello world");
        var dest = Path.Combine(_root, "dst", "big.bin");
        WriteAbsolute(dest + WorkflowPartFile.Suffix, "hello"); // a correct, incomplete prefix

        var outcome = await CreateStreamingNode(new WorkflowFileMapping(source, dest))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("hello world", File.ReadAllText(dest));
    }

    [Fact]
    public async Task StreamedCopy_TruncatesATornTail_AndCompletesCorrectly()
    {
        var source = WriteFile("src/big.bin", "hello world");
        var dest = Path.Combine(_root, "dst", "big.bin");
        // "hello" matches; "XX" is a torn/garbage tail from an interrupted flush.
        WriteAbsolute(dest + WorkflowPartFile.Suffix, "helloXX");

        await CreateStreamingNode(new WorkflowFileMapping(source, dest))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal("hello world", File.ReadAllText(dest));
    }

    [Fact]
    public async Task StreamedCopy_RestartsWhenThePartialDoesNotMatchTheSource()
    {
        var source = WriteFile("src/big.bin", "hello world");
        var dest = Path.Combine(_root, "dst", "big.bin");
        WriteAbsolute(dest + WorkflowPartFile.Suffix, "XXXXX"); // wrong content — must not be trusted

        await CreateStreamingNode(new WorkflowFileMapping(source, dest))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal("hello world", File.ReadAllText(dest));
    }

    private sealed class FakeProvider(IReadOnlyList<WorkflowFileMapping> mappings) : IFileCollectionDescriptorProvider
    {
        public string Key => "test";

        public IFileCollectionDescriptor Create(string payloadJson) => new FakeDescriptor(mappings);

        private sealed class FakeDescriptor(IReadOnlyList<WorkflowFileMapping> mappings) : IFileCollectionDescriptor
        {
            public ValueTask<IReadOnlyList<WorkflowFileMapping>> ResolveAsync(CancellationToken cancellationToken)
                => new(mappings);
        }
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }
}