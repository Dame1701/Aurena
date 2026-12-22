// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     Hands out shared <see cref="IRateLimiter" /> instances keyed by a logical name (usually a host,
///     e.g. "musicbrainz"). Every caller that asks for the same key receives the same limiter, so they
///     cooperate on a single request budget regardless of which plugin or assembly they live in.
/// </summary>
public interface IRateLimiterRegistry
{
    IRateLimiter Get(string key);
}

/// <summary>
///     A request to throttle a key to at least <see cref="MinInterval" /> between calls. Plugins register
///     these via <c>AddRateLimiter</c>; the registry coalesces duplicate keys to the most conservative
///     (longest) interval, so independent callers to the same host stay safe whatever order they register.
/// </summary>
public sealed record RateLimiterRegistration(string Key, TimeSpan MinInterval);