// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// The relocation behind a rename: the planner decides whether the folder should and can move, the submitter
// turns a plan into the durable node graph. Both are reached through the editor's save, but know nothing of it.
public sealed class AlbumRelocationTests : IDisposable
{
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Main",
        RootPath = "/pool"
    };
    private readonly List<string> _tempDirs = [];

    public AlbumRelocationTests()
    {
        _mediaPool.GetById(_pool.Id).Returns(_pool);
        _mediaPool.ToRelative(_pool.Id, Arg.Any<string>()).Returns(ci => ci.ArgAt<string>(1));
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Assess_NothingChanged_DoesNotWantAMove()
    {
        // Arrange
        var album = OpenAlbum(withFiles: true);

        // Act
        var assessment = await new AlbumRelocationPlanner(_mediaPool)
            .AssessAsync(album, "Album", "Artist", "Album", "Artist", folderSyncRequested: false);

        // Assert
        Assert.False(assessment.FolderMoveWanted);
        Assert.Null(assessment.Plan);
    }

    [Fact]
    public async Task Assess_ArtistRenamedAndFolderHasFiles_PlansTheMove()
    {
        // Arrange
        var album = OpenAlbum(withFiles: true);

        // Act
        var assessment = await new AlbumRelocationPlanner(_mediaPool)
            .AssessAsync(album, "Album", "New Artist", "Album", "Artist", folderSyncRequested: false);

        // Assert
        Assert.True(assessment.FolderMoveWanted);
        Assert.False(assessment.FolderMissing);
        Assert.NotNull(assessment.Plan);
        Assert.True(assessment.Plan.NameOrArtistChanged);
        Assert.Equal("New Artist", assessment.Plan.NewArtist);
    }

    [Fact]
    public async Task Assess_FolderSyncRequestedWithoutRename_PlansAMoveWithoutWriteTags()
    {
        // Arrange
        var album = OpenAlbum(withFiles: true);

        // Act
        var assessment = await new AlbumRelocationPlanner(_mediaPool)
            .AssessAsync(album, "Album", "Artist", "Album", "Artist", folderSyncRequested: true);

        // Assert
        Assert.NotNull(assessment.Plan);
        Assert.False(assessment.Plan.NameOrArtistChanged);
    }

    [Fact]
    public async Task Assess_FolderMissing_ReportsItAndPlansNothing()
    {
        // Arrange
        var album = OpenAlbum(withFiles: false);
        _mediaPool.Resolve(_pool.Id, album.DirectoryPath).Returns("/nowhere/at/all");

        // Act
        var assessment = await new AlbumRelocationPlanner(_mediaPool)
            .AssessAsync(album, "Album", "New Artist", "Album", "Artist", folderSyncRequested: false);

        // Assert
        Assert.True(assessment.FolderMoveWanted);
        Assert.True(assessment.FolderMissing);
        Assert.Null(assessment.Plan);
    }

    [Fact]
    public async Task Assess_UnresolvableFolder_CountsAsMissing()
    {
        // Arrange
        var album = OpenAlbum(withFiles: false);
        _mediaPool.Resolve(_pool.Id, album.DirectoryPath).Returns(string.Empty);

        // Act
        var assessment = await new AlbumRelocationPlanner(_mediaPool)
            .AssessAsync(album, "Album", "New Artist", "Album", "Artist", folderSyncRequested: false);

        // Assert
        Assert.True(assessment.FolderMissing);
        Assert.Null(assessment.AlbumDir);
    }

    [Fact]
    public async Task Submit_RenameCommitted_WritesTagsThenCopiesFlipsAndCleansUp()
    {
        // Arrange
        var plan = Plan(nameOrArtistChanged: true);

        // Act
        await new AlbumRelocationSubmitter(_mediaPool, _engine).SubmitAsync(plan);

        // Assert
        var definition = SubmittedDefinition();
        Assert.Equal(
            [WriteTagsNode.LogicalName, FileCopyNodeParameters.NodeName, AlbumPointerFlipNode.LogicalName, AlbumCleanupNode.LogicalName],
            definition.Nodes.Select(n => n.LogicalName));
        Assert.Equal(plan.AlbumId.ToString(), definition.ExclusiveKey?.ToString());
    }

    [Fact]
    public async Task Submit_FolderSyncOnly_SkipsWriteTags()
    {
        // Arrange
        var plan = Plan(nameOrArtistChanged: false);

        // Act
        await new AlbumRelocationSubmitter(_mediaPool, _engine).SubmitAsync(plan);

        // Assert
        Assert.Equal(
            [FileCopyNodeParameters.NodeName, AlbumPointerFlipNode.LogicalName, AlbumCleanupNode.LogicalName],
            SubmittedDefinition().Nodes.Select(n => n.LogicalName));
    }

    private WorkflowDefinition SubmittedDefinition()
    {
        var call = Assert.Single(_engine.ReceivedCalls());
        return Assert.IsType<WorkflowDefinition>(call.GetArguments()[0]);
    }

    private AlbumRelocationPlan Plan(bool nameOrArtistChanged)
        => new(AlbumId.Generate(), _pool.Id, "/pool/Artist/Album", "/pool", "Album", "New Artist", nameOrArtistChanged);

    private AlbumEntity OpenAlbum(bool withFiles)
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            DirectoryPath = "Artist/Album",
            MediaPool = _pool,
            MediaPoolId = _pool.Id
        };
        if (withFiles)
        {
            var dir = Path.Combine(Path.GetTempPath(), $"aurena-reloc-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "01.flac"), "x");
            _tempDirs.Add(dir);
            _mediaPool.Resolve(_pool.Id, album.DirectoryPath).Returns(dir);
        }

        return album;
    }
}
