// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
}
