// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data;
using Aurena.Core.MediaLibrary;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The grid's in-memory order, from the same rules the library query uses.
public sealed class AlbumSortRulesTests
{
    private static readonly Models.AlbumSnapshot AlphaLate = Snapshot("Alpha", 2001);
    private static readonly Models.AlbumSnapshot AlphaEarly = Snapshot("Alpha", 1999);
    private static readonly Models.AlbumSnapshot Beta = Snapshot("Beta", 1980);

    [Fact]
    public void Albums_sort_by_title_then_year()
    {
        // Arrange
        var albums = new[] { Beta, AlphaLate, AlphaEarly };

        // Act
        var sorted = albums.Order(AlbumSortRules.Comparer(AlbumSortMode.Album, descending: false)).ToList();

        // Assert
        Assert.Equal([AlphaEarly, AlphaLate, Beta], sorted);
    }

    [Fact]
    public void Descending_reverses_the_title_but_not_the_year_tie_break()
    {
        // Arrange
        var albums = new[] { AlphaLate, Beta, AlphaEarly };

        // Act
        var sorted = albums.Order(AlbumSortRules.Comparer(AlbumSortMode.Album, descending: true)).ToList();

        // Assert
        Assert.Equal([Beta, AlphaEarly, AlphaLate], sorted);
    }

    [Fact]
    public void Year_mode_follows_the_direction()
    {
        // Arrange
        var albums = new[] { AlphaLate, Beta, AlphaEarly };

        // Act
        var sorted = albums.Order(AlbumSortRules.Comparer(AlbumSortMode.Year, descending: true)).ToList();

        // Assert
        Assert.Equal([AlphaLate, AlphaEarly, Beta], sorted);
    }

    private static Models.AlbumSnapshot Snapshot(string name, uint year)
        => Models.AlbumSnapshot.From(new Models.Album(name, "Artist", year) { SortName = AlbumSortKey.For(name) });
}
