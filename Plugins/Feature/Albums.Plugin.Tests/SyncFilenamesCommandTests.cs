// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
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

// SyncFilenamesCommand renames each track's file to match its saved index + title, then re-points the
// in-memory tracks and persists the new paths. These pin the no-op short-circuit and the happy path's
// model update + persistence + AlbumUpdatedEvent. The rename planning/execution itself lives in
// AlbumFolderSyncServiceTests.
public sealed class SyncFilenamesCommandTests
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
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    public SyncFilenamesCommandTests()
    {
        _session = new TrackEditSession(_host.Tracks, _host.MoveTrack);
        _mediaPool.GetAllAsync().Returns([_pool]);
    }

    private Task RunAsync()
        => new SyncFilenamesCommand(_dialogs, _mediaPool, _folderSync, _audio, _trackId, _bus)
            .ExecuteAsync(new EditorContext(_host, _session, new AlbumSaveConflictGate(_trackId, _dialogs)));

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
        _host.Rows().Add(new TrackViewModel(track));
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
        await RunAsync();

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
            []));

        // Act
        await RunAsync();

        // Assert — the in-memory track is re-pointed in the same pool-relative form the database holds, the
        // new paths are persisted, and the library is notified.
        Assert.Equal("Artist/Album/01 - One.flac", track.FilePath);
        await _trackId.Received(1).UpdateTrackFilePathsAsync(
            Arg.Is<IReadOnlyDictionary<TrackId, string>>(d => d[track.Id] == "Artist/Album/01 - One.flac"));
        _bus.Received().Publish(Arg.Any<AlbumUpdatedEvent>());
    }

    [Fact]
    public async Task Execute_SomeRenamesFail_ReportsAllFailuresInOneAlert()
    {
        // Arrange — two files could not be renamed; one file was.
        var track = OpenAlbumWithTrack();
        var plan = new FilenameSyncPlan(
            [new FilenameRename(track.Id, "/pool/Artist/Album/track.flac", "/pool/Artist/Album/01 - One.flac", "/pool")],
            []);
        _folderSync.PlanFilenameSync(Arg.Any<IReadOnlyList<TrackEntity>>(), Arg.Any<IReadOnlyDictionary<MediaPoolId, string>>())
            .Returns(plan);
        _folderSync.ExecuteFilenameSync(plan).Returns(new FilenameSyncResult(
            new Dictionary<TrackId, string>(),
            [("a.flac", "in use"), ("b.flac", "read-only")]));

        // Act
        await RunAsync();

        // Assert — one alert names every failure, rather than one confirm dialog per file.
        await _dialogs.Received(1).AlertAsync(
            "Rename Failed", Arg.Is<string>(m => m.Contains("a.flac") && m.Contains("b.flac")));
        await _dialogs.DidNotReceive().ConfirmAsync("Rename Failed", Arg.Any<string>(), Arg.Any<string>());
    }
}
