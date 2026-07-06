using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;

namespace Album.Plugin.Tests;

// AlbumSaveWorkflow is the editor's save, lifted out of the view model. These pin the orchestration the
// view model used to own and that nothing else covered: the pre-save gates (incl. the folder-missing
// warning), the move decision, applying the coordinator's reported paths to the in-memory model, the
// AlbumUpdatedEvent, and the Aborted/Saved/Conflict outcome. The save mechanics themselves (sidecars,
// folder move, DB, deletion) are covered by AlbumSaveCoordinatorTests.
public sealed class AlbumSaveWorkflowTests : IDisposable
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IAlbumSaveCoordinator _coordinator = Substitute.For<IAlbumSaveCoordinator>();
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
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
    private readonly ITrackIdentificationService _trackId = Substitute.For<ITrackIdentificationService>();

    public AlbumSaveWorkflowTests()
    {
        _session = new TrackEditSession(_host.Tracks);
        // No written sidecar comes back by default → a plain successful save.
        _coordinator.ExecuteAsync(Arg.Any<ISaveAlbumProgressReporter>(), Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null));
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    private AlbumSaveWorkflow CreateWorkflow()
    {
        var stateLoader = new EditorStateLoader(
            _mediaPool, Substitute.For<ISidecarService>(), Substitute.For<ITrackFingerprintCoordinator>());
        var conflict = new AlbumSaveConflictGate(_trackId);
        return new AlbumSaveWorkflow(_host, _session, conflict, _dialogs, stateLoader, _coordinator, _audio, _bus);
    }

    // Sets up an open album with one track, an active session whose originals match the album. The album
    // carries a version and the DB reports the same one, so the concurrency gate finds no conflict and
    // passes without a dialog.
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
        // The album's track entities and the host's track view models wrap the same instances, as they do
        // in the running editor — so a moved-path update on album.Tracks is seen through the host.
        var track = new TrackEntity($"{directoryPath}/01.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(track);
        _host.Tracks.Add(new TrackViewModel(track));
        _host.SelectedTrackCollection.Returns(album);

        _session.IsActive = true;
        _session.EditCollectionName = "Album";
        _session.EditCollectionArtist = artist;
        _session.EditCollectionYear = "2000";
        _session.CaptureOriginals("Album", artist, "2000");
        _session.SubscribeAll();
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
        var outcome = await CreateWorkflow().ExecuteAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        await _coordinator.DidNotReceive().ExecuteAsync(
            Arg.Any<ISaveAlbumProgressReporter>(), Arg.Any<AlbumSaveRequest>());
    }

    [Fact]
    public async Task Execute_NoHeaderChange_SavesWithoutFolderMove()
    {
        // Arrange — a save with no name/artist change must not request a folder move.
        OpenAlbum();
        AlbumSaveRequest? captured = null;
        _coordinator.ExecuteAsync(Arg.Any<ISaveAlbumProgressReporter>(), Arg.Do<AlbumSaveRequest>(r => captured = r))
            .Returns(new AlbumSaveResult(null));

        // Act
        var outcome = await CreateWorkflow().ExecuteAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        Assert.False(captured!.HasFolderMove);
        _bus.Received().Publish(Arg.Any<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderMissing_UserDeclines_Aborts()
    {
        // Arrange — artist renamed but the folder can't be resolved; the user declines the warning.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(string.Empty); // unresolvable → folder missing
        // Decline the "folder not found" warning specifically (matched by its title + button); the
        // factory default accepts any other prompt.
        _dialogs.ConfirmAsync("Album Folder Not Found", Arg.Any<string>(), "Update Anyway").Returns(false);

        // Act
        var outcome = await CreateWorkflow().ExecuteAsync();

        // Assert — declining the warning aborts before anything is written.
        Assert.Equal(AlbumSaveOutcome.Aborted, outcome);
        await _coordinator.DidNotReceive().ExecuteAsync(
            Arg.Any<ISaveAlbumProgressReporter>(), Arg.Any<AlbumSaveRequest>());
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderMissing_UserAccepts_SavesMetadataOnly()
    {
        // Arrange — same, but the user accepts: the save proceeds with no folder move.
        OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(string.Empty);
        AlbumSaveRequest? captured = null;
        _coordinator.ExecuteAsync(Arg.Any<ISaveAlbumProgressReporter>(), Arg.Do<AlbumSaveRequest>(r => captured = r))
            .Returns(new AlbumSaveResult(null));

        // Act
        var outcome = await CreateWorkflow().ExecuteAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        Assert.False(captured!.HasFolderMove);
    }

    [Fact]
    public async Task Execute_ArtistRenamed_FolderPresent_RequestsMove_AndAppliesReportedPaths()
    {
        // Arrange — artist renamed and the folder exists with files, so a move is requested. The
        // coordinator reports the new paths, which the workflow must write back to the in-memory model.
        var album = OpenAlbum();
        _session.EditCollectionArtist = "New Artist";
        var dir = SeedTempDirWithFile();
        _mediaPool.Resolve(_pool.Id, "Artist/Album").Returns(dir);
        var track = _host.Tracks[0].Track;
        var moved = new Dictionary<TrackId, string>
        {
            [track.Id] = "New Artist/Album/01.flac"
        };

        AlbumSaveRequest? captured = null;
        _coordinator.ExecuteAsync(Arg.Any<ISaveAlbumProgressReporter>(), Arg.Do<AlbumSaveRequest>(r => captured = r))
            .Returns(new AlbumSaveResult(null, NewDirectoryPath: "New Artist/Album", NewTrackPaths: moved));

        // Act
        var outcome = await CreateWorkflow().ExecuteAsync();

        // Assert
        Assert.Equal(AlbumSaveOutcome.Saved, outcome);
        Assert.True(captured!.HasFolderMove);
        Assert.Equal("New Artist/Album/01.flac", track.FilePath); // moved path applied to the model
        Assert.Equal("New Artist/Album", album.DirectoryPath);
    }

    [Fact]
    public async Task Execute_CoordinatorReportsConflict_ReturnsConflict_AndRaisesNotice()
    {
        // Arrange — the coordinator rejects the write (another writer won the race).
        OpenAlbum();
        var conflict = new AlbumSaveConflictGate(_trackId);
        var stateLoader = new EditorStateLoader(
            _mediaPool, Substitute.For<ISidecarService>(), Substitute.For<ITrackFingerprintCoordinator>());
        _coordinator.ExecuteAsync(Arg.Any<ISaveAlbumProgressReporter>(), Arg.Any<AlbumSaveRequest>())
            .Returns(new AlbumSaveResult(null, true));
        var workflow = new AlbumSaveWorkflow(
            _host, _session, conflict, _dialogs, stateLoader, _coordinator, _audio, _bus);

        // Act
        var outcome = await workflow.ExecuteAsync();

        // Assert — the conflict is surfaced as a dismissable notice for the view.
        Assert.Equal(AlbumSaveOutcome.Conflict, outcome);
        Assert.NotNull(conflict.Notice);
    }
}