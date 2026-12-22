// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// AlbumSaveCommand is the editor's save, lifted out of the view model. These pin the orchestration the view
// model used to own: the pre-save gates (incl. the folder-missing warning), the metadata commit through the
// coordinator, the AlbumUpdatedEvent, the Aborted/Saved/Conflict outcome, and — on a rename — enqueuing the
// relocation workflow (§12.2) rather than moving files inline.
public sealed class AlbumSaveCommandTests : IDisposable
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly IAlbumSaveCoordinator _coordinator = Substitute.For<IAlbumSaveCoordinator>();
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly IAlbumEditorHost _host = EditorWorkflowTestDoubles.Host();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Main",
        RootPath = "/pool"
    };
    private readonly TrackEditSession _session;
    private readonly List<string> _tempDirs = [];
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    public AlbumSaveCommandTests()
    {
        _session = new TrackEditSession(_host.Tracks, _host.MoveTrack);
        // No written sidecar comes back by default → a plain successful save.
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null));
        _mediaPool.GetById(_pool.Id).Returns(_pool);
        // Relocation submission maps the computed absolute target back to a pool-relative path; a pass-through
        // is enough for these tests (they assert that a workflow is submitted, not its exact strings).
        _mediaPool.ToRelative(_pool.Id, Arg.Any<string>()).Returns(ci => ci.ArgAt<string>(1));
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    private Task<AlbumSaveOutcome> RunAsync(AlbumSaveConflictGate? gate = null)
    {
        var stateLoader = new EditorStateLoader(
            _mediaPool, Substitute.For<ISidecarService>(), Substitute.For<ITrackFingerprintCoordinator>());
        var command = new AlbumSaveCommand(
            _dialogs, stateLoader, _coordinator, _audio, new AlbumRelocationPlanner(_mediaPool),
            new AlbumRelocationSubmitter(_mediaPool, _engine));
        return command.ExecuteAsync(
            new EditorContext(_host, _session, gate ?? new AlbumSaveConflictGate(_trackId, _dialogs)));
    }

    // Sets up an open album with one track, an active session whose originals match the album. The album
    // carries a version and the DB reports the same one, so the concurrency gate finds no conflict.
    private AlbumEntity OpenAlbum(string artist = "Artist", string directoryPath = "Artist/Album")
    {
        var album = new AlbumEntity("Album", artist, 2000)
        {
            DirectoryPath = directoryPath,
            MediaPool = _pool,
            MediaPoolId = _pool.Id,
            Version = Guid.NewGuid()
        };
        _trackId.GetAlbumVersionAsync(album.Id).Returns(album.Version);
        var track = new TrackEntity($"{directoryPath}/01.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(track);
        _host.Rows().Add(new TrackViewModel(track));
        _host.SelectedTrackCollection.Returns(album);

        _session.IsActive = true;
        _session.Begin("Album", artist, "2000");
        return album;
    }

    private string SeedTempDirWithFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aurena-wf-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "01.flac"), "audio");
        _tempDirs.Add(dir);
        return dir;
    }

    [Fact]
    public async Task Execute_NoCollection_ReturnsAborted_AndDoesNotSave()
    {
        // Arrange — nothing open.
        _host.SelectedTrackCollection.Returns((TrackCollection?)null);

        // Act
        var outcome = await RunAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        await _coordinator.DidNotReceive().ExecuteAsync(Arg.Any<AlbumSaveRequest>());
    }

    [Fact]
    public async Task Execute_NoHeaderChange_SavesWithoutRelocating()
    {
        // Arrange — a save with no name/artist change must not enqueue a relocation.
        OpenAlbum();

        // Act
        var outcome = await RunAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderMissing_UserDeclines_Aborts()
    {
        // Arrange — artist renamed but the folder can't be resolved; the user declines the warning.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(string.Empty); // unresolvable → folder missing
        _dialogs.ConfirmAsync("Album Folder Not Found", Arg.Any<string>(), "Update Anyway").Returns(false);

        // Act
        var outcome = await RunAsync();

        // Assert — declining the warning aborts before anything is written.
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        await _coordinator.DidNotReceive().ExecuteAsync(Arg.Any<AlbumSaveRequest>());
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderMissing_UserAccepts_SavesMetadataOnly_NoRelocation()
    {
        // Arrange — same, but the user accepts: the save proceeds with no folder move.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(string.Empty);

        // Act
        var outcome = await RunAsync();

        // Assert — metadata saved, but there is no folder to move, so nothing is enqueued.
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderPresent_EnqueuesExclusiveRelocation()
    {
        // Arrange — artist renamed and the folder exists with files, so a relocation is enqueued.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        var dir = SeedTempDirWithFile();
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(dir);

        // Act
        var outcome = await RunAsync();

        // Assert — the save committed, and a single exclusive "Relocate" workflow for the album was submitted.
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        await _engine.Received(1).SubmitAsync(
            Arg.Is<WorkflowDefinition>(d => d.ExclusiveKey != null && d.Kind.StartsWith("Relocate")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_CoordinatorReportsConflict_ReturnsConflict_RaisesNotice_AndDoesNotRelocate()
    {
        // Arrange — the coordinator rejects the write (another writer won the race), even on a rename.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(SeedTempDirWithFile());
        var conflict = new AlbumSaveConflictGate(_trackId, _dialogs);
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, AlbumSaveStatus.Conflict));

        // Act
        var outcome = await RunAsync(conflict);

        // Assert — the conflict is surfaced, and nothing left saved means no relocation.
        Assert.Equal(AlbumSaveOutcome.Conflict, outcome);
        Assert.NotNull(conflict.Notice);
        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_CoordinatorReportsFailure_AlertsUser_AndDoesNotRelocate()
    {
        // Arrange — the commit failed (not a conflict), even on a rename.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(SeedTempDirWithFile());
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, AlbumSaveStatus.Failed));

        // Act
        var outcome = await RunAsync();

        // Assert — the user is told, nothing is reported saved, and no relocation chases a save that never landed.
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        await _dialogs.Received(1).AlertAsync("Save Failed", Arg.Any<string>());
        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    // ── Nothing is applied until the save lands ──────────────────────────────────

    [Fact]
    public async Task Execute_Saved_MirrorsEditsOntoTheModel_AndLeavesTheSessionClean()
    {
        // Arrange
        var album = OpenAlbum();
        _session.EditCollectionName = "Renamed";
        _host.Tracks[0].Edit.Name = "Renamed One";

        // Act
        var outcome = await RunAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        Assert.Equal("Renamed", album.Name);
        Assert.Equal("Renamed One", album.Tracks[0].Name);
        Assert.False(_session.HasUnsavedChanges);
    }

    [Fact]
    public async Task Execute_Saved_AsksTheHostToSortThenShowTheSavedEdits()
    {
        // Arrange
        OpenAlbum();
        _session.EditCollectionName = "Renamed";

        // Act
        await RunAsync();

        // Assert
        Received.InOrder(() =>
        {
            _host.ApplyEditedOrder();
            _host.RefreshAfterSave();
        });
    }

    [Fact]
    public async Task Execute_Conflict_DoesNotAskTheHostToShowAnything()
    {
        // Arrange
        OpenAlbum();
        _session.EditCollectionName = "Renamed";
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, AlbumSaveStatus.Conflict));

        // Act
        await RunAsync();

        // Assert
        _host.DidNotReceive().RefreshAfterSave();
    }

    [Fact]
    public async Task Execute_Conflict_LeavesTheModelAndTheSessionDirty()
    {
        // Arrange — an album with no sidecars, so dirtiness can only come from the edit fields themselves.
        var album = OpenAlbum();
        _session.EditCollectionName = "Renamed";
        _host.Tracks[0].Edit.Name = "Renamed One";
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, AlbumSaveStatus.Conflict));

        // Act
        await RunAsync();

        // Assert — the rejected edit is neither mirrored onto the model nor declared clean.
        Assert.Equal("Album", album.Name);
        Assert.Equal("One", album.Tracks[0].Name);
        Assert.True(_session.HasUnsavedChanges);
    }

    [Fact]
    public async Task Execute_CoordinatorThrows_LeavesTheModelAndTheSessionDirty()
    {
        // Arrange
        var album = OpenAlbum();
        _session.EditCollectionName = "Renamed";
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns<AlbumSaveResult>(_ => throw new IOException("disk full"));

        // Act
        var outcome = await RunAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        Assert.Equal("Album", album.Name);
        Assert.True(_session.HasUnsavedChanges);
    }

    // ── Playback only stops once the folder is really going to move ──────────────

    [Fact]
    public async Task Execute_ConflictOnRename_KeepsThePlayingAlbumPlaying()
    {
        // Arrange — the album is playing and a rename would move it, but the save is rejected.
        var album = OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(SeedTempDirWithFile());
        _audio.PlayingTrackCollection.Returns(album);
        _coordinator.ExecuteAsync(Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, AlbumSaveStatus.Conflict));

        // Act
        await RunAsync();

        // Assert
        _audio.DidNotReceive().Stop();
    }

    [Fact]
    public async Task Execute_SavedRename_StopsThePlayingAlbumBeforeItsFolderMoves()
    {
        // Arrange
        var album = OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(SeedTempDirWithFile());
        _audio.PlayingTrackCollection.Returns(album);

        // Act
        await RunAsync();

        // Assert
        _audio.Received(1).Stop();
        await _engine.Received(1).SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }
}
