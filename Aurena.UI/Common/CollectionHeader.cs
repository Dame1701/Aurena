// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The header strip shared by every collection detail view (album tracks, retro
///     modules, podcast episodes): a square <see cref="Artwork" /> tile on the left and a
///     caption to its right.  Carries the artwork-box chrome (size, rounded clip,
///     background) once so the detail views can never drift apart.
/// </summary>
/// <remarks>
///     The artwork visual is supplied per-plugin via the <see cref="Artwork" /> slot
///     (an <c>ArtworkImage</c>, a placeholder icon, or a composition of them), and an
///     optional hover-revealed <see cref="Overlay" /> hosts a context-menu button over
///     the artwork.
///     <para>
///         Simple consumers set <see cref="Title" /> / <see cref="Subtitle" /> for the
///         default caption.  Views that need an edit-mode toolbar or editable fields
///         supply the whole right-hand region through the <see cref="Details" /> slot,
///         which replaces the default caption when set.
///     </para>
/// </remarks>
public class CollectionHeader : TemplatedControl
{
    public static readonly StyledProperty<object?> ArtworkProperty =
        AvaloniaProperty.Register<CollectionHeader, object?>(nameof(Artwork));

    public static readonly StyledProperty<object?> OverlayProperty =
        AvaloniaProperty.Register<CollectionHeader, object?>(nameof(Overlay));

    public static readonly StyledProperty<double> ArtworkSizeProperty =
        AvaloniaProperty.Register<CollectionHeader, double>(nameof(ArtworkSize), 200);

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<CollectionHeader, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<CollectionHeader, string?>(nameof(Subtitle));

    public static readonly StyledProperty<object?> DetailsProperty =
        AvaloniaProperty.Register<CollectionHeader, object?>(nameof(Details));

    public object? Artwork
    {
        get => GetValue(ArtworkProperty);
        set => SetValue(ArtworkProperty, value);
    }

    public object? Overlay
    {
        get => GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    public double ArtworkSize
    {
        get => GetValue(ArtworkSizeProperty);
        set => SetValue(ArtworkSizeProperty, value);
    }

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

    public object? Details
    {
        get => GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }
}