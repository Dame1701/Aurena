// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Tests;

// WritePlaylistFileNode writes the export's .m3u8 manifest into the destination folder. These pin that it
// lands where told, holds the entries, and publishes atomically (no .part left behind) so a resumed run is safe.
public sealed class WritePlaylistFileNodeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-m3u-{Guid.NewGuid():N}");

    public WritePlaylistFileNodeTests()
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
    public async Task StartAsync_WritesTheM3u8_WithItsEntries_AndSucceeds()
    {
        var path = Path.Combine(_root, "My Mix.m3u8");
        var node = BoundNode(path,
            new PlaylistFileEntry("01 - Dreams.flac", 257, "Fleetwood Mac - Dreams"));

        var outcome = await node.StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        var text = await File.ReadAllTextAsync(path);
        Assert.StartsWith("#EXTM3U\n", text);
        Assert.Contains("#EXTINF:257,Fleetwood Mac - Dreams\n01 - Dreams.flac\n", text);
    }

    [Fact]
    public async Task StartAsync_CreatesTheDestinationFolder_WhenItDoesNotExistYet()
    {
        var path = Path.Combine(_root, "nested", "sub", "Album.m3u8");

        var outcome = await BoundNode(path, new PlaylistFileEntry("01 - A.flac", 100, "A"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(File.Exists(path));
    }

    // Atomic publish: nothing named ".part" survives a successful write, so a resumed run never sees a
    // half-written playlist as complete.
    [Fact]
    public async Task StartAsync_LeavesNoPartFileBehind()
    {
        var path = Path.Combine(_root, "Album.m3u8");

        await BoundNode(path, new PlaylistFileEntry("01 - A.flac", 100, "A"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Empty(Directory.EnumerateFiles(_root, "*" + WorkflowPartFile.Suffix));
    }

    // A UTF-8 BOM trips players that read the first bytes literally, so the ".m3u8" is written without one.
    [Fact]
    public async Task StartAsync_WritesUtf8WithoutABom()
    {
        var path = Path.Combine(_root, "Album.m3u8");

        await BoundNode(path, new PlaylistFileEntry("01 - A.flac", 100, "A"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
    }

    // An export destination is commonly a removable or network drive, so a write failure is transient. The node
    // must let it propagate — the engine then retries the node (skipping the audio nodes already done) rather
    // than this node swallowing it into a terminal fault. A file where the parent folder should be forces one.
    [Fact]
    public async Task StartAsync_LetsAWriteFailurePropagate_RatherThanSwallowingIt()
    {
        var blocker = Path.Combine(_root, "blocker");
        await File.WriteAllTextAsync(blocker, "not a directory");
        var path = Path.Combine(blocker, "Album.m3u8");

        await Assert.ThrowsAnyAsync<IOException>(
            () => BoundNode(path, new PlaylistFileEntry("01 - A.flac", 100, "A"))
                .StartAsync(new NoopContext(), CancellationToken.None));
    }

    private static WritePlaylistFileNode BoundNode(string playlistPath, params PlaylistFileEntry[] entries)
    {
        var node = new WritePlaylistFileNode();
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new WritePlaylistFileNodeParameters(playlistPath, [.. entries])));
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