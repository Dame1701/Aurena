// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// The analysis state of one track's loudness. Unanalysed is the absence of a stored row (never persisted);
// a persisted row is either Analysed (carries a valid Loudness) or Failed (analysis was attempted and
// couldn't produce a value — a corrupt/undecodable file). Failed is what stops a background resume from
// re-hammering the same broken file on every restart. (The transient "analysing" state is driven by scan
// progress, not stored, so it isn't a member here.)
public enum LoudnessState
{
    Unanalysed,
    Analysed,
    Failed
}