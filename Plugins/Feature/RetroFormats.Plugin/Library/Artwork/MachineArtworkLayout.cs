// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RetroFormats.Plugin.Library.Artwork;

// A single cell in the tile, in Grid coordinates (0-based Column/Row, plus spans for cells that
// straddle a 2×2 grid — e.g. the wide bottom cell when three machines are shown).
internal readonly record struct MachineArtworkCell(int Column, int Row, int ColumnSpan, int RowSpan);

// The full tiling of a collection's machines into a square: the grid dimensions, one cell per machine
// to draw, and — when there are more machines than cells — a trailing "+N" overflow cell.
//
// Layout by machine count: 1 = full; 2 = side-by-side halves; 3 = two on top, one wide beneath;
// 4 = quadrants; 5+ = three quadrants of machines plus a "+N" quadrant. Pure and deterministic so the
// tiling is unit-tested without a rendering surface.
internal sealed record MachineArtworkLayout(
    int Columns,
    int Rows,
    IReadOnlyList<MachineArtworkCell> MachineCells,
    MachineArtworkCell? OverflowCell,
    int OverflowCount)
{
    private static readonly MachineArtworkLayout Empty =
        new(1, 1, [], null, 0);

    private static MachineArtworkCell Cell(int column, int row, int columnSpan = 1, int rowSpan = 1)
        => new(column, row, columnSpan, rowSpan);

    // machineCount is the number of distinct machines the collection spans (Unknown / art-less machines
    // already filtered out by the caller). Returns Empty for a non-positive count so the caller shows its
    // generic fallback instead.
    public static MachineArtworkLayout Compose(int machineCount) => machineCount switch
    {
        <= 0 => Empty,
        1 => new MachineArtworkLayout(1, 1, [Cell(0, 0)], null, 0),
        2 => new MachineArtworkLayout(2, 1, [Cell(0, 0), Cell(1, 0)], null, 0),
        3 => new MachineArtworkLayout(2, 2, [Cell(0, 0), Cell(1, 0), Cell(0, 1, 2)], null, 0),
        4 => new MachineArtworkLayout(2, 2, [Cell(0, 0), Cell(1, 0), Cell(0, 1), Cell(1, 1)], null, 0),
        // Five or more: show the first three machines and collapse the rest into a "+N" cell.
        _ => new MachineArtworkLayout(2, 2, [Cell(0, 0), Cell(1, 0), Cell(0, 1)], Cell(1, 1), machineCount - 3)
    };
}