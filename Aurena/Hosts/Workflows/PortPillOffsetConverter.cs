// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia.Data.Converters;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Computes the horizontal <c>RenderTransform</c> that slides a content-sized port pill outward from the card
///     edge, so its inner edge only ever pokes <see cref="Poke" />px into the card regardless of the label's
///     width. The pill is laid out flush against the card edge (which measures and vertically-centres it
///     correctly); this offset — <c>±(width − poke)</c> — then shifts it at render time, which layout ignores.
///     <para>
///         Bound to the pill's own <c>Bounds.Width</c>. The parameter picks the direction: <c>"out"</c> for the
///         outbound pill (grow right, positive shift), anything else for the inbound pill (grow left, negative).
///     </para>
/// </summary>
internal sealed class PortPillOffsetConverter : IValueConverter
{
    /// <summary>How far the pill's inner edge sits inside the card — the "barely pokes in" amount.</summary>
    private const double Poke = 3d;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var width = value as double? ?? 0d;
        var sign = parameter as string == "out" ? 1d : -1d;
        return sign * Math.Max(width - Poke, 0d);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
