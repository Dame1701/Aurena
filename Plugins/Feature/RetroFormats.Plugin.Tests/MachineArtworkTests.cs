// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using RetroFormats.Plugin.Library.Artwork;

namespace RetroFormats.Plugin.Tests;

public class MachineArtworkTests
{
    [Theory]
    [InlineData(ComputerPlatform.C64, "c64.png")]
    [InlineData(ComputerPlatform.ZxSpectrum, "spectrum.png")]
    [InlineData(ComputerPlatform.AmstradCpc, "amstrad.png")]
    [InlineData(ComputerPlatform.Amiga, "amiga.png")]
    [InlineData(ComputerPlatform.Atari800, "atari800.png")]
    public void Maps_each_illustrated_machine_to_its_bundled_png(ComputerPlatform platform, string file)
    {
        var path = MachineArtwork.AssetPathFor(platform);
        Assert.Equal($"avares://RetroFormats.Plugin/Assets/machines/{file}", path);
        Assert.True(MachineArtwork.HasArtwork(platform));
    }

    [Fact]
    public void A_machine_without_artwork_has_none()
    {
        Assert.Null(MachineArtwork.AssetPathFor(ComputerPlatform.Unknown));
        Assert.False(MachineArtwork.HasArtwork(ComputerPlatform.Unknown));
    }

    [Fact]
    public void No_machines_yields_an_empty_layout_so_the_generic_icon_shows()
    {
        var layout = MachineArtworkLayout.Compose(0);
        Assert.Empty(layout.MachineCells);
        Assert.Null(layout.OverflowCell);
    }

    [Fact]
    public void One_machine_fills_the_tile()
    {
        var layout = MachineArtworkLayout.Compose(1);
        Assert.Equal((1, 1), (layout.Columns, layout.Rows));
        Assert.Single(layout.MachineCells);
        Assert.Null(layout.OverflowCell);
    }

    [Fact]
    public void Two_machines_split_side_by_side()
    {
        var layout = MachineArtworkLayout.Compose(2);
        Assert.Equal((2, 1), (layout.Columns, layout.Rows));
        Assert.Equal(2, layout.MachineCells.Count);
        Assert.Null(layout.OverflowCell);
    }

    [Fact]
    public void Three_machines_put_the_third_across_a_wide_bottom_cell()
    {
        var layout = MachineArtworkLayout.Compose(3);
        Assert.Equal((2, 2), (layout.Columns, layout.Rows));
        Assert.Equal(3, layout.MachineCells.Count);
        var third = layout.MachineCells[2];
        Assert.Equal(2, third.ColumnSpan);
        Assert.Equal(1, third.Row);
        Assert.Null(layout.OverflowCell);
    }

    [Fact]
    public void Four_machines_fill_the_quadrants()
    {
        var layout = MachineArtworkLayout.Compose(4);
        Assert.Equal((2, 2), (layout.Columns, layout.Rows));
        Assert.Equal(4, layout.MachineCells.Count);
        Assert.All(layout.MachineCells, c => Assert.Equal((1, 1), (c.ColumnSpan, c.RowSpan)));
        Assert.Null(layout.OverflowCell);
    }

    [Theory]
    [InlineData(5, 2)]
    [InlineData(7, 4)]
    public void Five_or_more_show_three_machines_plus_a_counted_overflow(int machineCount, int expectedOverflow)
    {
        var layout = MachineArtworkLayout.Compose(machineCount);
        Assert.Equal((2, 2), (layout.Columns, layout.Rows));
        Assert.Equal(3, layout.MachineCells.Count);
        Assert.NotNull(layout.OverflowCell);
        Assert.Equal(expectedOverflow, layout.OverflowCount);
    }
}