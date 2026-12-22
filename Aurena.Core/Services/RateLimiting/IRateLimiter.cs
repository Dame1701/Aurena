// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     Serialises calls to a rate-limited resource — typically a third-party HTTP API that enforces a
///     per-IP request rate — so the configured spacing is respected across every caller in the process.
/// </summary>
public interface IRateLimiter
{
    /// <summary>
    ///     Runs <paramref name="action" /> once the limiter's pacing allows, returning its result.
    ///     Calls through the same limiter are executed one at a time, honouring the configured interval.
    /// </summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default);
}