// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     A titled card used throughout editor views to group related settings.
///     Renders a small section label above a rounded, background-filled border
///     that contains arbitrary <see cref="ContentControl.Content" />.
/// </summary>
/// <remarks>
///     The content area is hosted in an <see cref="AnimatedHeightContentControl" />
///     (wired in the template), which animates the expand/collapse and grows freely
///     with its content while open.
///     <para>
///         The panel is collapsed by default. Set <see cref="IsExpanded" /> to
///         <c>true</c> (or bind it two-way) to expand it programmatically or to
///         persist state across sessions.  When <see cref="IsExpandable" /> is
///         <c>false</c> the panel is permanently open and the toggle is hidden.
///     </para>
/// </remarks>
public class SectionPanel : ContentControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SectionPanel, string>(nameof(Title), string.Empty);

    /// <summary>
    ///     Whether the content area is currently expanded.  Defaults to <c>false</c>.
    ///     Bind two-way to persist expanded state in a view-model.
    /// </summary>
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<SectionPanel, bool>(nameof(IsExpanded));

    /// <summary>
    ///     Whether the expand/collapse toggle icon is shown.  Defaults to <c>true</c>.
    ///     Set to <c>false</c> to hide the chevron and keep the panel permanently expanded.
    /// </summary>
    public static readonly StyledProperty<bool> IsExpandableProperty =
        AvaloniaProperty.Register<SectionPanel, bool>(nameof(IsExpandable), true);

    /// <summary>
    ///     Optional toolbar shown beneath the content, separated by a divider line — the
    ///     list/control-over-buttons look used by the editor list panels.  When <c>null</c>
    ///     no divider is drawn and the panel is just its content.
    /// </summary>
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<SectionPanel, object?>(nameof(Footer));

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool IsExpandable
    {
        get => GetValue(IsExpandableProperty);
        set => SetValue(IsExpandableProperty, value);
    }

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        var btn = e.NameScope.Find<Button>("PART_ToggleButton");
        if (btn is not null)
        {
            btn.Click += (_, _) => IsExpanded = !IsExpanded;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // A non-expandable panel is permanently open; keep IsExpanded in sync so the
        // content host (bound to IsExpanded) stays open and the chevron/header styles match.
        if (change.Property == IsExpandableProperty && !IsExpandable)
        {
            IsExpanded = true;
        }
    }
}