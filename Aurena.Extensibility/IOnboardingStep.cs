// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

/// <summary>
///     One step in the first-run onboarding tour, contributed by whoever owns the thing it points at — so the
///     host never hardcodes another plugin's feature into the tour it drives. The overlay collects every
///     registered step, orders by <see cref="Order" />, and clicks through them alongside its own core steps.
///     <para>
///         <b>Contributed and discovered.</b> A plugin registers an <c>IOnboardingStep</c> to say "your media
///         appears on my tab"; its absence removes that step, never the tour's correctness. The step is
///         behaviour-free (the overlay owns any side effect) — it names only what to show and which on-screen
///         anchor to spotlight.
///     </para>
/// </summary>
public interface IOnboardingStep
{
    /// <summary>Global sort key across every contributed and core step; lower runs first.</summary>
    int Order { get; }

    /// <summary>The step's heading.</summary>
    string Title { get; }

    /// <summary>The one- or two-line explanation shown under the heading.</summary>
    string Body { get; }

    /// <summary>
    ///     The anchor key of the control to spotlight (stamped with <c>OnboardingAnchors.AnchorKey</c> by the
    ///     same contributor). Empty means a centred card with no spotlight.
    /// </summary>
    string AnchorKey { get; }
}