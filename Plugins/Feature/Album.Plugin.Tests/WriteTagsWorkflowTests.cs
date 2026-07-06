using Album.Plugin.MediaScan;
using Album.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using AlbumEntity = Album.Plugin.Data.Models.Album;
using TrackEntity = Album.Plugin.Data.Models.AlbumTrack;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tests;

// WriteTagsWorkflow overwrites file tags from sidecars then commits the album/track details in one
// concurrency-gated transaction. These pin the confirm gate, the consolidated DB write, and the
// conflict notice — the orchestration lifted out of the view model.
public sealed class WriteTagsWorkflowTests
{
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
    private readonly ISidecarTagWriter _tagWriter = Substitute.For<ISidecarTagWriter>();
    private readonly ITrackIdentificationService _trackId = Substitute.For<ITrackIdentificationService>();

    public WriteTagsWorkflowTests()
    {
        _session = new TrackEditSession(_host.Tracks);
        _mediaPool.GetById(_pool.Id).Returns(_pool);
        _mediaPool.Resolve(_pool.Id, Arg.Any<string>())
            .Returns(ci => Path.Combine(_pool.RootPath, ci.ArgAt<string>(1)));
    }

    private WriteTagsWorkflow CreateWorkflow(AlbumSaveConflictGate? gate = null)
        => new(
            _host, _session, gate ?? new AlbumSaveConflictGate(_trackId), _dialogs, _mediaPool, _tagWriter, _trackId);

    private AlbumEntity OpenAlbumWithTrack()
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            MediaPool = _pool,
            MediaPoolId = _pool.Id,
            Version = Guid.NewGuid()
        };
        _trackId.GetAlbumVersionAsync(album.Id).Returns(album.Version);
        var track = new TrackEntity("Artist/Album/01.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = _pool.Id
        };
        var vm = new TrackViewModel(track)
        {
            OriginalSidecar = new Models.TrackSidecar
            {
                Title = "One",
                TrackNumber = 1,
                DiscNumber = 1
            }
        };
        _host.Tracks.Add(vm);
        _host.SelectedTrackCollection.Returns(album);
        return album;
    }

    [Fact]
    public async Task Execute_UserDeclinesConfirm_WritesNothing()
    {
        // Arrange
        OpenAlbumWithTrack();
        // Decline the specific write-tags prompt the workflow raises (matched by its title + button).
        _dialogs.ConfirmAsync("Write Tags from Sidecars", Arg.Any<string>(), "Write Tags").Returns(false);

        // Act
        await CreateWorkflow().ExecuteAsync();

        // Assert — no tag write and no DB commit when the user backs out.
        await _tagWriter.DidNotReceive().WriteTagsFromSidecarsAsync(
            Arg.Any<IReadOnlyList<(string, string, Models.TrackSidecar?)>>(),
            Arg.Any<Models.AlbumSidecar?>(), Arg.Any<IProgress<(int, string)>>(), Arg.Any<CancellationToken>());
        await _trackId.DidNotReceive().SaveAlbumEditAsync(
            Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
            Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
            Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_Album_CommitsDetailsUnderConcurrencyGate()
    {
        // Arrange — a normal write-tags on an album.
        var album = OpenAlbumWithTrack();

        // Act
        await CreateWorkflow().ExecuteAsync();

        // Assert — the consolidated album save was issued with the album's id and the track's details.
        await _trackId.Received(1).SaveAlbumEditAsync(
            album.Id, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
            Arg.Any<IReadOnlyList<string>>(),
            Arg.Is<IReadOnlyList<TrackDetailUpdate>>(u => u.Count == 1 && u[0].Name == "One"),
            Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_ConflictOnCommit_RaisesNotice()
    {
        // Arrange — the consolidated save is rejected by the concurrency check.
        OpenAlbumWithTrack();
        var gate = new AlbumSaveConflictGate(_trackId);
        _trackId.SaveAlbumEditAsync(
                Arg.Any<AlbumId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<uint>(),
                Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyList<TrackDetailUpdate>>(),
                Arg.Any<IReadOnlyDictionary<TrackId, string>?>(), Arg.Any<Guid>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(AlbumUpdateOutcome.Conflict);

        // Act
        await CreateWorkflow(gate).ExecuteAsync();

        // Assert — the user is shown the dismissable "changed elsewhere" notice.
        Assert.NotNull(gate.Notice);
    }
}