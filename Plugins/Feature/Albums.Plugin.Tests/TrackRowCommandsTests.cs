// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Albums.Plugin.Tracks;
using ReactiveUI;
using AlbumTrack = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// A row's buttons are given when it is built, and act on that row.
public sealed class TrackRowCommandsTests
{
    [Fact]
    public void A_row_buttons_are_handed_the_row_they_belong_to()
    {
        // Arrange
        TrackViewModel? movedUp = null;
        var row = new TrackViewModel(new AlbumTrack("a.flac"), self => new TrackRowCommands(
            ReactiveCommand.Create(() => { movedUp = self; }), Inert(), Inert(), Inert()));

        // Act
        row.MoveUpCommand.Execute(null);

        // Assert
        Assert.Same(row, movedUp);
    }

    [Fact]
    public void A_row_built_without_a_list_has_buttons_that_can_run_and_do_nothing()
    {
        // Arrange
        var row = new TrackViewModel(new AlbumTrack("a.flac"));

        // Act
        var exception = Record.Exception(() => row.ShowInfoCommand.Execute(null));

        // Assert
        Assert.Null(exception);
    }

    private static ICommand Inert() => ReactiveCommand.Create(() => { });
}
