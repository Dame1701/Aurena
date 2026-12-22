// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// A media-grid tile is only ever as wide as its column, so it trims both caption lines to fit and hovering
// the caption is how the full name is read. These guard what that tooltip carries — including the tiles
// that have nothing worth hovering, which must show no popup at all rather than an empty one.
public sealed class CollectionTileTests
{
    [Fact]
    public void The_caption_tooltip_carries_the_title_and_subtitle_in_full()
    {
        var tile = new CollectionTile
        {
            Title = "The Dark Side of the Moon (50th Anniversary Remaster)",
            Subtitle = "Pink Floyd"
        };

        Assert.Equal("The Dark Side of the Moon (50th Anniversary Remaster)", tile.CaptionTip?.Title);
        Assert.Equal("Pink Floyd", tile.CaptionTip?.Subtitle);
    }

    [Fact]
    public void A_tile_with_no_subtitle_hovers_its_title_alone()
    {
        var tile = new CollectionTile
        {
            Title = "Unknown Album",
            Subtitle = "   "
        };

        Assert.Equal("Unknown Album", tile.CaptionTip?.Title);
        Assert.Null(tile.CaptionTip?.Subtitle);
    }

    [Fact]
    public void A_tile_with_nothing_to_read_has_no_tooltip()
    {
        var tile = new CollectionTile();

        Assert.Null(tile.CaptionTip);
    }

    [Fact]
    public void A_tile_that_loses_its_caption_loses_its_tooltip()
    {
        // The repeater recycles tiles: one reused for an item with no name of its own must not keep
        // hovering the previous item's.
        var tile = new CollectionTile
        {
            Title = "Kind of Blue"
        };

        tile.Title = null;

        Assert.Null(tile.CaptionTip);
    }
}
