// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     A rate limiter that guarantees a minimum interval between the completion of one call and the start
///     of the next. Calls are fully serialised through a single gate, so a shared instance lets multiple
///     callers cooperate on one host's request budget.
/// </summary>
public sealed class MinIntervalRateLimiter(TimeSpan minInterval) : IRateLimiter
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = minInterval - (DateTime.UtcNow - _lastRequest);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct);
            }

            try
            {
                return await action(ct);
            }
            finally
            {
                // Measure the next interval from when this call finished, matching the original
                // MusicBrainz client behaviour (spacing applies whether the call succeeded or threw).
                _lastRequest = DateTime.UtcNow;
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}