// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Common;

/// <summary>
///     One frequency band's live state. Deliberately <i>not</i> reactive: nothing binds to these, and
///     nothing observes them. The bars are drawn from the compositor's frame clock, which reads whatever
///     the latest values happen to be — so raising change notifications here bought nothing and cost a
///     property notification per band per spectrum message (~20 a message, ~62 messages a second), each of
///     which used to trigger its own repaint.
/// </summary>
internal sealed class VuBandViewModel(string frequencyLabel)
{
    public string FrequencyLabel { get; } = frequencyLabel;

    /// <summary>Normalised audio level for this band (0 = silence, 1 = full scale).</summary>
    public float Level { get; set; }

    /// <summary>Held peak level that decays slowly — used to draw the peak marker.</summary>
    public float PeakLevel { get; set; }
}