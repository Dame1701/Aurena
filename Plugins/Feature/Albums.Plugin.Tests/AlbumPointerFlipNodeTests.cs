// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// AlbumPointerFlipNode is the relocation's commit point: after the copy, it re-points the DB at the new
// folder via the existing version-gated SaveAlbumEditAsync, carrying the album's unchanged name/artist/year.
public sealed class AlbumPointerFlipNodeTests
{
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IAlbumStoreDouble _repository = Substitute.For<IAlbumStoreDouble>();
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    private AlbumPointerFlipNode CreateBoundNode(AlbumId albumId, string targetDirRelative)
    {
        var node = new AlbumPointerFlipNode(
            _repository, _mediaPool, _trackId, NullLogger<AlbumPointerFlipNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new AlbumPointerFlipNodeParameters(albumId, targetDirRelative)));
        return node;
    }

    private AlbumEntity SetUpAlbum()
    {
        var poolId = MediaPoolId.Generate();
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            MediaPoolId = poolId,
            DirectoryPath = "Artist/Album",
            Version = Guid.NewGuid()
        };
        album.Tracks.Add(new TrackEntity("01.flac")
        {
            Name = "One",
            Index = 1
        });
        _repository.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);
        _mediaPool.Resolve(poolId, "New Artist/Album").Returns("/pool/New Artist/Album");
        _mediaPool.ToRelative(poolId, Arg.Any<string>()).Returns(ci => ci.ArgAt<string>(1));
        return album;
    }

    [Fact]
    public async Task StartAsync_CommitsNewPathsAndDirectory_UnderCurrentVersion_AndSucceeds()
    {
        // Arrange
        var album = SetUpAlbum();

        // Act
        var outcome = await CreateBoundNode(album.Id, "New Artist/Album")
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — the version-gated commit carried the unchanged metadata, the new relative paths, the new
        // directory, and the album's current version, with no track-detail changes.
        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        await _trackId.Received(1).SaveAlbumEditAsync(
            album.Id, "Album", "Artist", 2000u, Arg.Any<IReadOnlyList<string>>(),
            Arg.Is<IReadOnlyList<TrackDetailUpdate>>(u => u.Count == 0),
            Arg.Is<IReadOnlyDictionary<TrackId, string>?>(p => p != null && p.Count == 1),
            album.Version, "New Artist/Album", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_Conflict_ReturnsFailed_SoTheEngineRetries()
    {
        // Arrange — another writer bumped the version; the version-gated commit is rejected.
        var album = SetUpAlbum();
        _trackId.SaveAlbumEditAsync(
                Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
                Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
                Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(AlbumUpdateOutcome.Conflict);

        // Act
        var outcome = await CreateBoundNode(album.Id, "New Artist/Album")
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert — Failed drives a retry that reloads a fresh version.
        Assert.Equal(WorkflowOutcome.Failed, outcome);
    }

    [Fact]
    public async Task StartAsync_AlbumDeleted_Faults()
    {
        // Arrange
        _repository.GetAlbumByIdReadOnlyAsync(Arg.Any<AlbumId>()).Returns((AlbumEntity?)null);

        // Act
        var outcome = await CreateBoundNode(AlbumId.Generate(), "New Artist/Album")
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert
        Assert.Equal(WorkflowOutcome.Faulted, outcome);
    }

    [Fact]
    public Task StartAsync_CommitFailed_Faults() => AssertFaultsWhenCommitReturns(AlbumUpdateOutcome.Failed);

    [Fact]
    public Task StartAsync_AlbumVanishedDuringCommit_Faults() => AssertFaultsWhenCommitReturns(AlbumUpdateOutcome.NotFound);

    // A commit that threw, or an album that vanished mid-flight, is not a retryable version race. The outcome
    // enum is internal, so a helper keeps it out of the public test signatures.
    private async Task AssertFaultsWhenCommitReturns(AlbumUpdateOutcome saveOutcome)
    {
        // Arrange
        var album = SetUpAlbum();
        _trackId.SaveAlbumEditAsync(
                Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
                Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
                Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(saveOutcome);

        // Act
        var outcome = await CreateBoundNode(album.Id, "New Artist/Album")
            .StartAsync(Substitute.For<IWorkflowNodeContext>(), CancellationToken.None);

        // Assert
        Assert.Equal(WorkflowOutcome.Faulted, outcome);
    }
}
