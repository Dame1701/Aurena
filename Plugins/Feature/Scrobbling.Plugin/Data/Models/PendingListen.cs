// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Data.Models;

/// <summary>
///     A durable row in the scrobble outbox: a listen that became eligible and is awaiting delivery to the
///     service. Persisted so a listen is never lost to an outage or a restart. Stores plain
///     provider-agnostic metadata (not typed ids) — the outbox is self-contained and outlives the source a
///     track came from. <see cref="Id" /> is an autoincrement key that also preserves submission order.
/// </summary>
internal sealed class PendingListen
{
    public long Id { get; set; }

    /// <summary>Which service this row is destined for — see <c>ScrobbleTargets</c>. One row per target.</summary>
    public string Target { get; set; } = string.Empty;

    public string TrackName { get; set; } = string.Empty;

    public string ArtistName { get; set; } = string.Empty;

    public string? ReleaseName { get; set; }

    public long DurationTicks { get; set; }

    public DateTime ListenedAtUtc { get; set; }

    /// <summary>How many delivery attempts have failed — drives the retry backoff.</summary>
    public int AttemptCount { get; set; }

    /// <summary>Earliest UTC time the flush loop should retry; null means "due now".</summary>
    public DateTime? NextAttemptUtc { get; set; }
}