// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// WriteTagsNode re-derives the album's file set + sidecars from the (already-committed) album and wraps the
// existing per-file writer. These pin that it resolves each track to "<album dir>/<file name>", drives the
// writer, and returns the right outcome.
public sealed class WriteTagsNodeTests
{
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IAlbumRepository _repository = Substitute.For<IAlbumRepository>();
    private readonly ISidecarService _sidecars = Substitute.For<ISidecarService>();
    private readonly ISidecarTagWriter _writer = Substitute.For<ISidecarTagWriter>();

    private WriteTagsNode CreateBoundNode(AlbumId albumId)
    {
        var node = new WriteTagsNode(_repository, _mediaPool, _sidecars, _writer, NullLogger<WriteTagsNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new WriteTagsNodeParameters(albumId)));
        return node;
    }

    [Fact]
    public async Task StartAsync_WritesTagsFromSidecars_ForEachTrack_AndSucceeds()
    {
        // Arrange — a two-track album resolving to /pool/Artist/Album.
        var poolId = MediaPoolId.Generate();
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            MediaPoolId = poolId,
            DirectoryPath = "Artist/Album"
        };
        album.Tracks.Add(new TrackEntity("01.flac")
        {
            Name = "One",
            Index = 1
        });
        album.Tracks.Add(new TrackEntity("02.flac")
        {
            Name = "Two",
            Index = 2
        });

        _repository.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);
        _mediaPool.Resolve(poolId, "Artist/Album").Returns("/pool/Artist/Album");
        _sidecars.ReadAlbumAsync(Arg.Any<string>()).Returns(new Models.AlbumSidecar());
        _sidecars.ReadAsync(Arg.Any<string>()).Returns(_ => new Models.TrackSidecar
        {
            Title = "x"
        });

        // Act
        var outcome = await CreateBoundNode(album.Id).StartAsync(
            Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — the writer is driven with both tracks resolved to "<album dir>/<file name>".
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        await _writer.Received(1).WriteTagsFromSidecarsAsync(
            Arg.Is<IReadOnlyList<(string AbsPath, string TrackName, Models.TrackSidecar? Sidecar)>>(items =>
                items.Count == 2
                && items[0].AbsPath == Path.Combine("/pool/Artist/Album", "01.flac")
                && items[1].AbsPath == Path.Combine("/pool/Artist/Album", "02.flac")),
            Arg.Any<Models.AlbumSidecar?>(), Arg.Any<IProgress<(int, string)>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_AlbumDeleted_FaultsWithoutWriting()
    {
        // Arrange — the album vanished since the workflow was queued.
        _repository.GetAlbumByIdReadOnlyAsync(Arg.Any<AlbumId>()).Returns((AlbumEntity?)null);

        // Act
        var outcome = await CreateBoundNode(AlbumId.Generate()).StartAsync(
            Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — terminal fault (it will never reappear), and nothing written.
        Assert.Equal(WorkflowOutcome.Faulted, outcome);
        await _writer.DidNotReceive().WriteTagsFromSidecarsAsync(
            Arg.Any<IReadOnlyList<(string, string, Models.TrackSidecar?)>>(),
            Arg.Any<Models.AlbumSidecar?>(), Arg.Any<IProgress<(int, string)>>(), Arg.Any<CancellationToken>());
    }
}