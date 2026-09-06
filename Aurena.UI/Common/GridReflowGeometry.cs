// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media.Transformation;

namespace Aurena.UI.Common;

/// <summary>
///     The arithmetic behind a collection grid's reflow animation, kept apart from the tile it drives so it
///     can be reasoned about — and tested — on its own.
///     <para>
///         A grid tile is sized and positioned entirely by the repeater's layout, so it cannot be animated
///         towards a new slot: by the time anything knows the grid has reflowed, the tile is already in it.
///         The move is animated the other way round — the tile is handed a transform that draws it back in
///         the slot it just left, and the transition to identity is it arriving where it already is.
///     </para>
/// </summary>
internal static class GridReflowGeometry
{
    /// <summary>
    ///     The transform that draws a tile arranged in <paramref name="to" /> exactly over
    ///     <paramref name="from" /> — the slot it occupied before the grid reflowed. Both rects are in the
    ///     repeater's coordinates, and the transform assumes a top-left render transform origin.
    /// </summary>
    public static TransformOperations InverseOf(Rect from, Rect to)
    {
        var builder = TransformOperations.CreateBuilder(2);

        // Declared order is application order — unlike the CSS this syntax borrows from, which reads right
        // to left. Scale first, so the offset that follows is a plain distance in the grid's coordinates
        // rather than one the scale has shrunk along with the tile.
        builder.AppendScale(from.Width / to.Width, from.Height / to.Height);
        builder.AppendTranslate(from.X - to.X, from.Y - to.Y);

        return builder.Build();
    }
}
