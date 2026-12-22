// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Tracks;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// The pre-write concurrency gate: a stale album asks the user whether to overwrite the other writer's
// changes. The prompt goes through IEditorDialogs, so both answers can be driven here.
public sealed class AlbumSaveConflictGateTests
{
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
    private readonly IAlbumEditStore _trackId = Substitute.For<IAlbumEditStore>();

    private AlbumEntity StaleAlbum(out Guid currentVersion)
    {
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            Version = Guid.NewGuid()
        };
        currentVersion = Guid.NewGuid();
        _trackId.GetAlbumVersionAsync(album.Id).Returns(currentVersion);
        return album;
    }

    [Fact]
    public async Task ConfirmNoConflict_VersionUnchanged_ProceedsWithoutAsking()
    {
        // Arrange
        var album = new AlbumEntity("Album", "Artist", 2000)
        {
            Version = Guid.NewGuid()
        };
        _trackId.GetAlbumVersionAsync(album.Id).Returns(album.Version);

        // Act
        var proceed = await new AlbumSaveConflictGate(_trackId, _dialogs).ConfirmNoConflictAsync(album);

        // Assert
        Assert.True(proceed);
        await _dialogs.DidNotReceive().ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ConfirmNoConflict_StaleAndUserOverwrites_AdoptsTheCurrentVersion()
    {
        // Arrange
        var album = StaleAlbum(out var currentVersion);

        // Act
        var proceed = await new AlbumSaveConflictGate(_trackId, _dialogs).ConfirmNoConflictAsync(album);

        // Assert — the save's version check will now pass against the other writer's row.
        Assert.True(proceed);
        Assert.Equal(currentVersion, album.Version);
        await _dialogs.Received(1).ConfirmAsync("Album Changed Elsewhere", Arg.Any<string>(), "Overwrite");
    }

    [Fact]
    public async Task ConfirmNoConflict_StaleAndUserDeclines_AbortsAndKeepsTheLoadedVersion()
    {
        // Arrange
        var album = StaleAlbum(out _);
        var loadedVersion = album.Version;
        _dialogs.ConfirmAsync("Album Changed Elsewhere", Arg.Any<string>(), "Overwrite").Returns(false);

        // Act
        var proceed = await new AlbumSaveConflictGate(_trackId, _dialogs).ConfirmNoConflictAsync(album);

        // Assert
        Assert.False(proceed);
        Assert.Equal(loadedVersion, album.Version);
    }
}
