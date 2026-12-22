// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The bottom action bar shared by every collection / detail view that offers a "back to the
///     grid" button (album tracks, retro modules, podcast episodes, playlists, the sidecar editors and
///     global search). Carries the full-bleed <c>footer-bar</c> chrome (top divider, background, padding)
///     and the three-column layout once, so the detail footers can never drift apart.
/// </summary>
/// <remarks>
///     The standard 40×40 back button lives on the right and is built in — set <see cref="BackCommand" />
///     (and, where the back button is mode-dependent, <see cref="IsBackVisible" />) rather than hand-rolling
///     it. <see cref="BackDescription" /> supplies the button's tooltip detail line.
///     <para>
///         The centre carries an optional <see cref="CentreText" /> caption (e.g. a track / result count);
///         the <see cref="LeftContent" /> and <see cref="RightContent" /> slots host each view's own extra
///         buttons or status text (edit-mode clusters, a media-pool indicator, a confirm button). The back
///         button always sits after <see cref="RightContent" /> in the right column.
///     </para>
/// </remarks>
public class DetailFooterBar : TemplatedControl
{
    public static readonly StyledProperty<object?> LeftContentProperty =
        AvaloniaProperty.Register<DetailFooterBar, object?>(nameof(LeftContent));

    public static readonly StyledProperty<object?> RightContentProperty =
        AvaloniaProperty.Register<DetailFooterBar, object?>(nameof(RightContent));

    public static readonly StyledProperty<string?> CentreTextProperty =
        AvaloniaProperty.Register<DetailFooterBar, string?>(nameof(CentreText));

    public static readonly StyledProperty<object?> CentreContentProperty =
        AvaloniaProperty.Register<DetailFooterBar, object?>(nameof(CentreContent));

    public static readonly StyledProperty<bool> IsCentreContentActiveProperty =
        AvaloniaProperty.Register<DetailFooterBar, bool>(nameof(IsCentreContentActive));

    public static readonly StyledProperty<ICommand?> BackCommandProperty =
        AvaloniaProperty.Register<DetailFooterBar, ICommand?>(nameof(BackCommand));

    public static readonly StyledProperty<bool> IsBackVisibleProperty =
        AvaloniaProperty.Register<DetailFooterBar, bool>(nameof(IsBackVisible), true);

    public static readonly StyledProperty<string?> BackDescriptionProperty =
        AvaloniaProperty.Register<DetailFooterBar, string?>(nameof(BackDescription));

    public object? LeftContent
    {
        get => GetValue(LeftContentProperty);
        set => SetValue(LeftContentProperty, value);
    }

    public object? RightContent
    {
        get => GetValue(RightContentProperty);
        set => SetValue(RightContentProperty, value);
    }

    public string? CentreText
    {
        get => GetValue(CentreTextProperty);
        set => SetValue(CentreTextProperty, value);
    }

    /// <summary>A live readout that takes over the centre while <see cref="IsCentreContentActive" /> holds.</summary>
    public object? CentreContent
    {
        get => GetValue(CentreContentProperty);
        set => SetValue(CentreContentProperty, value);
    }

    /// <summary>Whether the centre currently belongs to <see cref="CentreContent" /> rather than the caption.</summary>
    public bool IsCentreContentActive
    {
        get => GetValue(IsCentreContentActiveProperty);
        set => SetValue(IsCentreContentActiveProperty, value);
    }

    public ICommand? BackCommand
    {
        get => GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }

    public bool IsBackVisible
    {
        get => GetValue(IsBackVisibleProperty);
        set => SetValue(IsBackVisibleProperty, value);
    }

    public string? BackDescription
    {
        get => GetValue(BackDescriptionProperty);
        set => SetValue(BackDescriptionProperty, value);
    }
}