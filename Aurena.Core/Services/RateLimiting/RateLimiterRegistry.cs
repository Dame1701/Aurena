// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     Builds one shared <see cref="MinIntervalRateLimiter" /> per registered key, coalescing duplicate
///     keys to the longest requested interval. An unknown key returns a non-throttling limiter and logs
///     once, so a missing registration degrades to "no throttling" rather than a crash.
/// </summary>
internal sealed class RateLimiterRegistry : IRateLimiterRegistry
{
    private static readonly IRateLimiter PassThrough = new MinIntervalRateLimiter(TimeSpan.Zero);

    private readonly IReadOnlyDictionary<string, MinIntervalRateLimiter> _limiters;
    private readonly ILogger<RateLimiterRegistry> _logger;
    private readonly ConcurrentDictionary<string, byte> _warned = new(StringComparer.OrdinalIgnoreCase);

    public RateLimiterRegistry(IEnumerable<RateLimiterRegistration> registrations,
        ILogger<RateLimiterRegistry> logger)
    {
        _logger = logger;
        _limiters = registrations
            .GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => new MinIntervalRateLimiter(g.Max(r => r.MinInterval)),
                StringComparer.OrdinalIgnoreCase);
    }

    public IRateLimiter Get(string key)
    {
        if (_limiters.TryGetValue(key, out var limiter))
        {
            return limiter;
        }

        if (_warned.TryAdd(key, 0))
        {
            _logger.LogWarning(
                "No rate limiter registered for key '{Key}'; calls will not be throttled", key);
        }

        return PassThrough;
    }
}