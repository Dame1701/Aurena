// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     What hovering a media-grid tile's caption shows: the tile's name and, under it, whatever the tile
///     puts on its second line — an album's artist, a retro collection's track count. Both in full, because
///     a tile is only ever as wide as its column and trims them to fit.
/// </summary>
/// <remarks>
///     A control of its own rather than markup inside <see cref="CollectionTile" />'s template, because a
///     tooltip's content is not part of the template it is declared in — it is handed to a popup, gets no
///     templated parent, and a <c>TemplateBinding</c> inside it would quietly resolve to nothing.  Its own
///     template can bind to its own properties normally, which keeps the type sizes and brushes in the
///     theme where the rest of the app's styling lives.
/// </remarks>
internal sealed class CollectionTileTip : TemplatedControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<CollectionTileTip, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<CollectionTileTip, string?>(nameof(Subtitle));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }
}
