// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// How a stored loudness value was obtained — its provenance. This is what lets a scan know whether a row is
// worth replacing: a cheap tag read must never clobber an expensive deep analysis, and a deep sweep can skip
// what it has already measured. The members are declared in ascending authority so the scanning precedence
// (see LoudnessOriginRules) is a simple ordinal comparison; do not reorder without updating that rule.
//
//   None            — provenance unknown (a row migrated from before this field existed). Lowest authority.
//   AppleSoundCheck — Apple's Sound Check (iTunNORM) tag, read at scan time. Approximate, track-only.
//   ReplayGainTag   — a REPLAYGAIN_* / R128_* tag, read at scan time. The open standard, more precise.
//   DeepAnalysis    — measured from the decoded audio (EBU R128 / ReplayGain). Authoritative. Highest.
public enum LoudnessOrigin
{
    None = 0,
    AppleSoundCheck = 1,
    ReplayGainTag = 2,
    DeepAnalysis = 3
}