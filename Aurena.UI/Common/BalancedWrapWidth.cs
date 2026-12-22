// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Common;

/// <summary>
///     How wide wrapped text should actually be drawn, given the width it is allowed.
///     <para>
///         A cap decides how many lines a run of text needs; it is a poor answer to how wide those lines
///         should be. Text a word or two over the cap draws one full line and a stub, which reads as
///         broken in a way the same text spilling by a dozen words does not — so every string ends up
///         hand-tuned to a number nobody at the call site knows.
///     </para>
///     <para>
///         The number of lines is not negotiable, only the width that produces them: this finds the
///         narrowest width that still wraps to the same height the cap does, which is what CSS calls
///         balanced text. Two lines come out roughly even and a tooltip is never wider than its words.
///     </para>
/// </summary>
internal static class BalancedWrapWidth
{
    /// <summary>
    ///     The narrowest width, within <paramref name="tolerance" />, that measures no taller than
    ///     <paramref name="cap" /> does.
    ///     <para>
    ///         <paramref name="heightAt" /> is the layout itself — a width in, the height it wraps to out
    ///         — which is all this needs to know and what lets the rule be checked without a rendered
    ///         control. It is assumed monotonic, as wrapping is: narrower never draws shorter.
    ///     </para>
    ///     <para>
    ///         Content whose height ignores its width has no width this can argue for and is driven to
    ///         nothing. That is safe where a caller measures at the width returned and uses the size that
    ///         comes back, because an element that will not shrink reports the size it wants regardless.
    ///     </para>
    /// </summary>
    public static double Narrowest(Func<double, double> heightAt, double cap, double tolerance = 1d)
    {
        if (double.IsNaN(cap) || double.IsInfinity(cap) || cap <= 0)
        {
            return cap; // nothing constrains it, so there is no balance to strike
        }

        var tallestWanted = heightAt(cap);
        var tooNarrow = 0d;
        var wideEnough = cap;

        // Halving rather than stepping: a 320-wide cap settles in nine measures of a few words, and the
        // alternative is a measure per pixel on every hover.
        while (wideEnough - tooNarrow > tolerance)
        {
            var middle = (tooNarrow + wideEnough) / 2;
            if (heightAt(middle) <= tallestWanted)
            {
                wideEnough = middle;
            }
            else
            {
                tooNarrow = middle;
            }
        }

        return wideEnough;
    }
}
