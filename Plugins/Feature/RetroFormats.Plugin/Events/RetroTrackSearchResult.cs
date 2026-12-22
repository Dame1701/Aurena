// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Events;

// A matched subsong paired with a frozen view of its collection, produced by the retro global-search
// provider (RetroTrackSnapshot + the collection summary — no live entity).
internal sealed record RetroTrackSearchResult(RetroTrackSnapshot Track, RetroCollectionSummary Collection);