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
///     A caution in a settings row: a warning glyph and a line of text, in the description's own
///     typography.
///     <para>
///         It exists because the shape was hand-built at four call sites from a horizontal
///         <c>StackPanel</c>, an icon and a <c>TextBlock</c> — and a horizontal StackPanel measures its
///         children with infinite width, so the <c>TextWrapping</c> each of them set never fired and every
///         warning long enough to matter ran off the edge of the panel and was clipped. Wrapping is the
///         whole reason this is a control: the text takes the width the glyph leaves and wraps inside it.
///     </para>
/// </summary>
public class WarningLine : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<WarningLine, string?>(nameof(Text));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
