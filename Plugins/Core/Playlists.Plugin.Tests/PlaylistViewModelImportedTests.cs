// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MessageBus;
using IconPacks.Avalonia.PhosphorIcons;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;

namespace Playlists.Plugin.Tests;

// Pins the imported-playlist affordances on the grid tile: the pill/glyph, the menu-button visibility, and
// the Delete command that removes only the database rows.
public sealed class PlaylistViewModelImportedTests
{
    private readonly IMemoryMessageBus _bus = Substitute.For<IMemoryMessageBus>();
    private readonly ISmartPlaylistRefresher _refresher = Substitute.For<ISmartPlaylistRefresher>();

    private PlaylistViewModel CreateViewModel(string? importedFromPath = null, bool isBuiltIn = false)
    {
        var snapshot = PlaylistSnapshot.From(
            new Playlist("My Mix")
            {
                ImportedFromPath = importedFromPath,
                IsBuiltIn = isBuiltIn
            });
        return new PlaylistViewModel(_bus, _refresher, snapshot);
    }

    [Fact]
    public void An_imported_playlist_reports_imported_and_shows_the_menu_button()
    {
        var vm = CreateViewModel("/some/Mix.m3u8");

        Assert.True(vm.IsImported);
        Assert.True(vm.ShowMenuButton);
        // The big glyph stays the ordinary playlist icon; the "linked" mark is the corner overlay.
        Assert.Equal(PackIconPhosphorIconsKind.Playlist, vm.TypeIcon.PhosphorKind);
        Assert.Equal(PackIconPhosphorIconsKind.LinkSimple, vm.LinkedOverlayIcon.PhosphorKind);
        Assert.Equal("/some/Mix.m3u8", vm.LinkedToPath);
    }

    [Fact]
    public void A_user_playlist_is_deletable_and_shows_the_menu_button()
    {
        var vm = CreateViewModel();

        Assert.False(vm.IsImported);
        Assert.True(vm.CanDelete);
        Assert.True(vm.ShowMenuButton); // for its Delete entry, even with no contributed actions
    }

    [Fact]
    public void A_built_in_playlist_cannot_be_deleted_and_hides_the_menu_button()
    {
        var vm = CreateViewModel(isBuiltIn: true);

        Assert.False(vm.CanDelete);
        Assert.False(vm.ShowMenuButton); // no contributed actions and not deletable
    }

    [Fact]
    public void Delete_with_no_confirm_bound_removes_the_playlist_by_id_and_touches_no_files()
    {
        var vm = CreateViewModel("/some/Mix.m3u8");

        vm.DeleteCommand.Execute(null);

        _bus.Received(1).Publish(Arg.Is<RemovePlaylistEvent>(e => e.Id == vm.Snapshot.Id));
    }

    [Fact]
    public void Delete_confirmed_by_the_view_removes_the_playlist()
    {
        var vm = CreateViewModel("/some/Mix.m3u8");
        vm.ConfirmDelete = () => Task.FromResult(true);

        vm.DeleteCommand.Execute(null);

        _bus.Received(1).Publish(Arg.Is<RemovePlaylistEvent>(e => e.Id == vm.Snapshot.Id));
    }

    [Fact]
    public void Delete_declined_by_the_view_leaves_the_playlist_alone()
    {
        var vm = CreateViewModel("/some/Mix.m3u8");
        vm.ConfirmDelete = () => Task.FromResult(false);

        vm.DeleteCommand.Execute(null);

        _bus.DidNotReceive().Publish(Arg.Any<RemovePlaylistEvent>());
    }
}