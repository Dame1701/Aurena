// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// SyncFilenamesWorkflow renames each track's file to match its saved index + title, then re-points the
// in-memory tracks and persists the new paths. These pin the no-op short-circuit and the happy path's
// model update + persistence + AlbumUpdatedEvent. The rename planning/execution itself lives in
// AlbumFolderSyncServiceTests.
public sealed class SyncFilenamesWorkflowTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
    private readonly IAlbumFolderSyncService _folderSync = Substitute.For<IAlbumFolderSyncService>();
    private readonly IAlbumEditorHost _host = EditorWorkflowTestDoubles.Host();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly MediaPool _pool = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Main",
        RootPath = "/pool"
    };
    private readonly TrackEditSession _session;
    private readonly ITrackIdentificationService _trackId = Substitute.For<ITrackIdentificationService>();

    public SyncFilenamesWorkflowTests()
    {
        _session = new TrackEditSession(_host.Tracks);
        _mediaPool.GetAllAsync().Returns([_pool]);
    }

    private SyncFilenamesWorkflow CreateWorkflow()
        => new(
            _host, _session, _dialogs, _mediaPool, _folderSync, _audio, _trackId, _bus);

    private TrackEntity OpenAlbumWithTrack()
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            MediaPool = _pool,
            MediaPoolId = _pool.Id
        };
        var track = new TrackEntity("Artist/Album/track.flac")
        {
            Name = "One",
            Index = 1,
            MediaPoolId = _pool.Id
        };
        album.Tracks.Add(track);
        _host.Tracks.Add(new TrackViewModel(track));
        _host.SelectedTrackCollection.Returns(album);
        return track;
    }

    [Fact]
    public async Task Execute_NoRenamesNeeded_DoesNothing()
    {
        // Arrange — every file already matches; the plan is empty.
        OpenAlbumWithTrack();
        _folderSync.PlanFilenameSync(Arg.Any<IReadOnlyList<TrackEntity>>(), Arg.Any<IReadOnlyDictionary<MediaPoolId, string>>())
            .Returns(new FilenameSyncPlan([], []));

        // Act
        await CreateWorkflow().ExecuteAsync();

        // Assert
        await _trackId.DidNotReceive().UpdateTrackFilePathsAsync(Arg.Any<IReadOnlyDictionary<TrackId, string>>());
        _bus.DidNotReceive().Publish(Arg.Any<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Execute_RenamesApplied_RepointsTracks_PersistsPaths_AndPublishes()
    {
        // Arrange — one file is renamed; the result reports its new relative + absolute paths.
        var track = OpenAlbumWithTrack();
        var plan = new FilenameSyncPlan(
            [new FilenameRename(track.Id, "/pool/Artist/Album/track.flac", "/pool/Artist/Album/01 - One.flac", "/pool")],
            []);
        _folderSync.PlanFilenameSync(Arg.Any<IReadOnlyList<TrackEntity>>(), Arg.Any<IReadOnlyDictionary<MediaPoolId, string>>())
            .Returns(plan);
        _folderSync.ExecuteFilenameSync(plan).Returns(new FilenameSyncResult(
            new Dictionary<TrackId, string>
            {
                [track.Id] = "Artist/Album/01 - One.flac"
            },
            new Dictionary<TrackId, string>
            {
                [track.Id] = "/pool/Artist/Album/01 - One.flac"
            },
            []));

        // Act
        await CreateWorkflow().ExecuteAsync();

        // Assert — the in-memory track is re-pointed, the new relative paths are persisted, and the
        // library is notified.
        Assert.Equal("/pool/Artist/Album/01 - One.flac", track.FilePath);
        await _trackId.Received(1).UpdateTrackFilePathsAsync(
            Arg.Is<IReadOnlyDictionary<TrackId, string>>(d => d[track.Id] == "Artist/Album/01 - One.flac"));
        _bus.Received().Publish(Arg.Any<AlbumUpdatedEvent>());
    }
}