// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     The shared body layout for every dialog: the dialog's main <see cref="ContentControl.Content" /> fills
///     the top, and its <see cref="Footer" /> (the buttons) is pinned to the bottom with a consistent gap
///     above it — so every dialog has the same button area regardless of what buttons it carries. The gap and
///     the footer's alignment live once in the template (<c>Themes/Controls/DialogLayout.axaml</c>); a dialog
///     supplies only its content and its buttons. Sits inside <see cref="WindowDialog" />, which adds the
///     uniform edge inset around the whole thing.
/// </summary>
public class DialogLayout : ContentControl
{
    /// <summary>The dialog's button area, laid out as the bottom bar. Typically a <c>dialog-buttons</c> row.</summary>
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<DialogLayout, object?>(nameof(Footer));

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }
}