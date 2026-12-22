// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Search;

// Relevance bands for ranking a candidate string against a search query, strongest first. The members are
// ordered best→worst so a lower ordinal is a better match and the enum sorts directly. Public because both
// the feature plugins (Album, RetroFormats) and the host rank against this shared vocabulary — it is the
// contract that makes results from different plugins comparable in one merged list.
public enum MatchTier
{
    // candidate equals the query (case-insensitive)
    ExactTitle,

    // candidate starts with the query
    TitlePrefix,

    // a word within the candidate starts with the query
    WordPrefix,

    // the query appears somewhere in the candidate
    Substring,

    // no match — excluded from results
    None
}