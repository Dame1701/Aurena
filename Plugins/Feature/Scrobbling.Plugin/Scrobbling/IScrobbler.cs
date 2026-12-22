// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     Submits listens to an external scrobbling service. One implementation per destination
///     (<see cref="ListenBrainzScrobbler" />, <see cref="LastFmScrobbler" />); the queue and flush loop fan
///     out across every registered scrobbler, matching queued rows to it by <see cref="Target" />.
/// </summary>
internal interface IScrobbler
{
    /// <summary>The destination this scrobbler delivers to — see <see cref="ScrobbleTargets" />.</summary>
    string Target { get; }

    /// <summary>Whether this service is enabled and has the credentials to submit — the enqueue/flush gate.</summary>
    bool IsActive { get; }

    /// <summary>
    ///     Submits a completed listen. Returns the outcome so the flush loop can tell a transient failure
    ///     (keep and retry) from a permanent rejection (dead-letter) — it must never throw for an ordinary
    ///     network/service failure.
    /// </summary>
    Task<ScrobbleResult> SubmitListenAsync(Listen listen, CancellationToken ct);

    /// <summary>
    ///     Best-effort "now playing" ping. Ephemeral: if it fails there is nothing to retry, so this returns
    ///     void and swallows failures.
    /// </summary>
    Task UpdatePlayingNowAsync(Listen listen, CancellationToken ct);
}

/// <summary>Outcome of a submit attempt.</summary>
internal enum ScrobbleResult
{
    /// <summary>Accepted by the service; drop it from the queue.</summary>
    Submitted,

    /// <summary>Network/service failure; keep it and retry later.</summary>
    TransientFailure,

    /// <summary>Rejected as invalid (bad payload) or unauthorized; retrying will never succeed — dead-letter it.</summary>
    PermanentFailure
}