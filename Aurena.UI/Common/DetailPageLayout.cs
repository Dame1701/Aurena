// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     The page frame shared by every collection / detail view (album tracks, retro modules, podcast
///     episodes, playlists, the sidecar editors and global search). It splits the page into a padded
///     <see cref="ContentControl.Content" /> body and a full-bleed <see cref="Footer" />, so the footer's
///     divider and background run edge-to-edge to the surrounding frame (matching the hub tabs' footers)
///     while the body keeps a comfortable inset.
/// </summary>
/// <remarks>
///     The body inset is <see cref="BodyPadding" /> (the host content region must therefore add no padding
///     of its own); the footer is laid out flush. Put the view's scrollable content in <c>Content</c> and a
///     <see cref="DetailFooterBar" /> in <see cref="Footer" />.
/// </remarks>
public class DetailPageLayout : ContentControl
{
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<DetailPageLayout, object?>(nameof(Footer));

    public static readonly StyledProperty<Thickness> BodyPaddingProperty =
        AvaloniaProperty.Register<DetailPageLayout, Thickness>(nameof(BodyPadding), new Thickness(10));

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public Thickness BodyPadding
    {
        get => GetValue(BodyPaddingProperty);
        set => SetValue(BodyPaddingProperty, value);
    }
}