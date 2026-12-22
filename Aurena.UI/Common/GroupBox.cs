// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aurena.UI.Common;

/// <summary>
///     A "fieldset" group: arbitrary <see cref="ContentControl.Content" /> inside a rounded border, with a
///     <see cref="Header" /> label straddling the top border line (top-left). Use to visually separate
///     related blocks that sit on one surface — e.g. two service panels within a single settings section.
/// </summary>
/// <remarks>
///     The header's <see cref="HeaderBackground" /> defaults to the section-card colour so the label cleanly
///     "cuts" the border line; override it when placing the box on a differently-coloured surface.
/// </remarks>
public class GroupBox : ContentControl
{
    public static readonly StyledProperty<string> HeaderProperty =
        AvaloniaProperty.Register<GroupBox, string>(nameof(Header), string.Empty);

    /// <summary>
    ///     The solid colour painted behind the header label so it breaks the border line. Defaults (via the
    ///     control theme) to the section-card background; set it to the surrounding surface colour otherwise.
    /// </summary>
    public static readonly StyledProperty<IBrush?> HeaderBackgroundProperty =
        AvaloniaProperty.Register<GroupBox, IBrush?>(nameof(HeaderBackground));

    public string Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public IBrush? HeaderBackground
    {
        get => GetValue(HeaderBackgroundProperty);
        set => SetValue(HeaderBackgroundProperty, value);
    }
}