// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.IO.Compression;
using System.Text.Json;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Tests;

// ZipBundleNode bundles an export's produced files into one .zip beside the loose output. These pin that it
// lands where told, holds the named entries, publishes atomically, and skips an already-complete archive.
public sealed class ZipBundleNodeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-zip-{Guid.NewGuid():N}");

    public ZipBundleNodeTests()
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

    [Fact]
    public async Task StartAsync_WritesTheZip_WithItsNamedEntries_AndSucceeds()
    {
        var one = SourceFile("01 - Dreams.flac", "audio-one");
        var two = SourceFile("Rumours.m3u8", "#EXTM3U\n");
        var zipPath = Path.Combine(_root, "Rumours.zip");

        var outcome = await BoundNode(zipPath,
                new ZipBundleEntry(one, "Rumours/01 - Dreams.flac"),
                new ZipBundleEntry(two, "Rumours/Rumours.m3u8"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        using var archive = ZipFile.OpenRead(zipPath);
        Assert.Equal(
            new[]
            {
                "Rumours/01 - Dreams.flac",
                "Rumours/Rumours.m3u8"
            },
            archive.Entries.Select(e => e.FullName).OrderBy(n => n).ToArray());
    }

    [Fact]
    public async Task StartAsync_PreservesEachEntrysContent()
    {
        var source = SourceFile("01 - A.flac", "the audio bytes");
        var zipPath = Path.Combine(_root, "Album.zip");

        await BoundNode(zipPath, new ZipBundleEntry(source, "Album/01 - A.flac"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        using var archive = ZipFile.OpenRead(zipPath);
        await using var stream = archive.GetEntry("Album/01 - A.flac")!.Open();
        using var reader = new StreamReader(stream);
        Assert.Equal("the audio bytes", await reader.ReadToEndAsync());
    }

    // Atomic publish: nothing named ".part" survives a successful bundle, so a resumed run never sees a
    // half-written archive as complete.
    [Fact]
    public async Task StartAsync_LeavesNoPartFileBehind()
    {
        var source = SourceFile("01 - A.flac", "audio");
        var zipPath = Path.Combine(_root, "Album.zip");

        await BoundNode(zipPath, new ZipBundleEntry(source, "Album/01 - A.flac"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Empty(Directory.EnumerateFiles(_root, "*" + WorkflowPartFile.Suffix));
    }

    // A completed archive from an earlier run is left untouched — the same skip-what-is-done rule the encode
    // node follows, so a resumed export does not rebuild what already landed.
    [Fact]
    public async Task StartAsync_SkipsAnArchiveThatAlreadyExists()
    {
        var zipPath = Path.Combine(_root, "Album.zip");
        await File.WriteAllTextAsync(zipPath, "pretend this is a finished archive");

        var outcome = await BoundNode(zipPath, new ZipBundleEntry(SourceFile("a.flac", "x"), "Album/a.flac"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.Equal("pretend this is a finished archive", await File.ReadAllTextAsync(zipPath));
    }

    // A write failure is transient (an export target is commonly a removable/network drive), so it propagates
    // and the engine retries the node rather than this swallowing it into a terminal fault.
    [Fact]
    public async Task StartAsync_LetsAWriteFailurePropagate_RatherThanSwallowingIt()
    {
        var blocker = Path.Combine(_root, "blocker");
        await File.WriteAllTextAsync(blocker, "not a directory");
        var zipPath = Path.Combine(blocker, "Album.zip");

        await Assert.ThrowsAnyAsync<IOException>(
            () => BoundNode(zipPath, new ZipBundleEntry(SourceFile("a.flac", "x"), "Album/a.flac"))
                .StartAsync(new NoopContext(), CancellationToken.None));
    }

    private string SourceFile(string name, string content)
    {
        var path = Path.Combine(_root, "src", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static ZipBundleNode BoundNode(string zipPath, params ZipBundleEntry[] entries)
    {
        var node = new ZipBundleNode();
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new ZipBundleNodeParameters(zipPath, [.. entries])));
        return node;
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }
}