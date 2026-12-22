// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// The scanning precedence rules for loudness provenance, in one pure, testable place. Two writers can both
// have a value for the same track (a tag read at scan time and a deep analysis), so a rule decides which
// wins: a lower-authority source never overwrites a higher one, but an equal-or-higher one always may.
//
// Concretely this makes the two rules the user cares about fall out for free:
//   * a tag scan never replaces a deep analysis (ReplayGainTag/AppleSoundCheck < DeepAnalysis), and
//   * a deep sweep skips tracks already deep-analysed (see NeedsDeepAnalysis) and refreshes anything else.
public static class LoudnessOriginRules
{
    // Whether a value arriving from <paramref name="incoming" /> may overwrite a stored value that came from
    // <paramref name="existing" />. Equal authority is allowed (a re-measure refreshes in place); only a
    // strict downgrade is refused. Authority is the enum's ordinal (declared low→high).
    public static bool Supersedes(LoudnessOrigin incoming, LoudnessOrigin existing)
        => incoming >= existing;

    // Whether a deep sweep should (re-)analyse a track given its current stored origin and state. It skips a
    // track already deep-analysed (nothing better to produce) and one marked Failed (a broken file the resume
    // must not re-hammer); everything else — unanalysed, or holding only a tag-derived value — is measured.
    public static bool NeedsDeepAnalysis(LoudnessOrigin origin, LoudnessState state)
        => state != LoudnessState.Failed && origin != LoudnessOrigin.DeepAnalysis;
}