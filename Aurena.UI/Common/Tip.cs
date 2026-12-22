// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.UI.Common;

/// <summary>
///     The contents of a tooltip: a title naming the thing and a line explaining it.
///     <para>
///         Every tooltip in the app was already this shape, hand-built from a StackPanel and two TextBlocks
///         at each of some eighty call sites — which meant the typography, the accent on the title and the
///         wrapping were eighty separate decisions that happened to agree. This is that shape as one
///         control, so they agree by construction.
///     </para>
///     <para>
///         Either half may be omitted: a title alone is a label for something whose name is the whole
///         explanation, and a description alone is a plain hint (though a bare string works for that too).
///         <see cref="ContentControl.Content" /> adds elements below the description for the rare tooltip
///         that lists something.
///     </para>
/// </summary>
public class Tip : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<Tip, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<Tip, string?>(nameof(Description));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>
    ///     Draw at the narrowest width that costs no extra line, rather than at whatever the width cap
    ///     allows.
    ///     <para>
    ///         The cap is what stops a long description ruling a line across the screen, and it is a bad
    ///         answer to how wide a short one should be: text a word over it draws a full line and a stub.
    ///         Deciding it here rather than per call site is the point of this control existing — eighty
    ///         tooltips tuned to a number none of them names is the problem it was made to end, and a
    ///         length tuned to the cap is that problem wearing a different hat.
    ///     </para>
    ///     <para>
    ///         The height is measured, never assumed, so a tooltip that carries more than text through
    ///         <see cref="ContentControl.Content" /> is balanced on what it actually draws. The final
    ///         measure is the one that decides the size: an element that will not shrink reports the width
    ///         it wants and is given it, whatever the search settled on.
    ///     </para>
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var narrowest = BalancedWrapWidth.Narrowest(
            width => base.MeasureOverride(availableSize.WithWidth(width)).Height, availableSize.Width);

        return base.MeasureOverride(availableSize.WithWidth(narrowest));
    }
}
