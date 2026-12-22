// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// WriteTagsCommand now confirms, runs the optimistic conflict gate, then hands a recoverable write-tags
// workflow to the engine (§12.1) — the file writing and DB commit moved into WriteTagsNode. These pin the
// confirm gate and that the correct workflow is (or isn't) submitted.
public sealed class WriteTagsCommandTests
{
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly IAlbumEditorHost _host = EditorWorkflowTestDoubles.Host();
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    private Task RunAsync(AlbumSaveConflictGate? gate = null)
        => new WriteTagsCommand(_dialogs, _engine).ExecuteAsync(new EditorContext(
            _host,
            new TrackEditSession(_host.Tracks, _host.MoveTrack),
            gate ?? new AlbumSaveConflictGate(_trackId, _dialogs)));

    private AlbumEntity OpenAlbumWithTrack()
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            MediaPoolId = MediaPoolId.Generate(),
            Version = Guid.NewGuid()
        };
        // The pre-write conflict gate reads the current version; match it so there is no conflict.
        _trackId.GetAlbumVersionAsync(album.Id).Returns(album.Version);
        var vm = new TrackViewModel(new TrackEntity("Artist/Album/01.flac")
        {
            Name = "One",
            Index = 1
        })
        {
            OriginalSidecar = new TrackSidecar
            {
                Title = "One",
                TrackNumber = 1,
                DiscNumber = 1
            }
        };
        _host.Rows().Add(vm);
        _host.SelectedTrackCollection.Returns(album);
        return album;
    }

    [Fact]
    public async Task Execute_UserDeclinesConfirm_SubmitsNothing()
    {
        // Arrange
        OpenAlbumWithTrack();
        // Decline the specific write-tags prompt the workflow raises (matched by its title + button).
        _dialogs.ConfirmAsync("Write Tags from Sidecars", Arg.Any<string>(), "Write Tags").Returns(false);

        // Act
        await RunAsync();

        // Assert — nothing is queued when the user backs out.
        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_Album_SubmitsWriteTagsWorkflowForTheAlbum()
    {
        // Arrange — a normal write-tags on an album with no version conflict.
        var album = OpenAlbumWithTrack();

        // Act
        await RunAsync();

        // Assert — a single-node, safe-to-overlap write-tags workflow was submitted for this album.
        await _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d =>
                d.ExclusiveKey == null
                && d.Nodes.Length == 1
                && d.Nodes[0].LogicalName == "write-tags"
                && ((WriteTagsNodeParameters)d.Nodes[0].Parameters).AlbumId == album.Id),
            Arg.Any<CancellationToken>());
    }
}