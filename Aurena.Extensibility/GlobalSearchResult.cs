// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Extensibility;

// One row in the unified global-search results list, contributed by an IGlobalSearchProvider. A pure,
// immutable value: it carries what the list renders (Title, Subtitle, Format badge) plus the identity the
// host needs to open it (CollectionId + optional FocusTrackId), and nothing else. Opening is by identity —
// the host re-hydrates the owning plugin's native collection through its ITrackStore and navigates — so the
// host never learns the contributing plugin's domain types, and no live aggregate or behaviour rides on the
// result.
public sealed record GlobalSearchResult
{
    // What the row shows, and the primary text the host ranks against (album / track / collection name).
    public required string Title { get; init; }

    // Secondary line — artist, album, or podcast — also considered when ranking. Null when there is none.
    public string? Subtitle { get; init; }

    // The badge shown beside the title to make the kind clear (a file format like "FLAC"/"SID", or a
    // collection Kind like "Album"/"Retro"). A structured MediaBadge, not a bare string, so the row colours it
    // by category and a badge filter can select on its stable Key — the same value the owning plugin resolves
    // everywhere else through the IBadgeRegistry.
    public required MediaBadge Badge { get; init; }

    // An optional second badge shown beside Badge, for a qualifier the format alone can't convey — e.g. the
    // source machine of a chiptune ("Amstrad" / "Spectrum"), since ".ay" reads the same for both. Null (the
    // default) shows only the primary badge, as album / podcast rows do.
    public MediaBadge? SecondaryBadge { get; init; }

    // The collection to open. The host re-hydrates it via ITrackStore, so a plain Guid is enough — no
    // plugin-specific id type crosses the boundary.
    public required Guid CollectionId { get; init; }

    // Set when the hit is a track within the collection, so the host opens the collection focused on it.
    // Null for a collection-level hit (album / feed), which opens without a focused track.
    public TrackId? FocusTrackId { get; init; }

    // The contributing plugin's identity glyph (a Phosphor icon name, e.g. "Cpu"), shown on the result's
    // grid tile when the collection has no cached artwork — so a coverless retro/album/podcast tile carries
    // its source's icon instead of a blank card. A plain name keeps this contract UI-free; the host resolves
    // it to an icon. Null leaves a coverless tile blank, as before.
    public string? FallbackIcon { get; init; }
}