// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Sockets;

namespace Aurena.Core.Services.RateLimiting;

/// <summary>
///     Retry for the third-party APIs behind <see cref="IRateLimiter" />. These services drop connections
///     sporadically — MusicBrainz in particular closes TLS handshakes under load, which surfaces as an
///     <see cref="IOException" /> ("unexpected EOF") wrapped in an <see cref="HttpRequestException" /> — and a
///     single dropped call otherwise degrades a whole operation (a CD rip losing its metadata and ripping as
///     "Unknown Album").
///     <para>
///         <b>Each attempt goes back through the limiter</b>, which is the entire reason this lives here rather
///         than as a loop inside the caller's action: a retry is another request against the same per-IP budget,
///         so it has to be paced like one. Retrying inside <see cref="IRateLimiter.ExecuteAsync{T}" /> would fire
///         the retries back-to-back while holding the gate — hammering a service that is already struggling, and
///         breaking the very budget the limiter exists to keep.
///     </para>
/// </summary>
public static class RateLimiterRetryExtensions
{
    /// <summary>Base backoff; the limiter's own spacing is applied on top of this before each retry.</summary>
    private static readonly TimeSpan BaseDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    ///     Runs <paramref name="action" /> through the limiter, retrying transient transport failures with
    ///     exponential backoff. Only the transport is retried: an exception the caller raises from parsing or
    ///     interpreting the response (a "not found", a malformed payload) is not transient and propagates on the
    ///     first attempt, so keep response handling outside the delegate.
    /// </summary>
    /// <param name="attempts">Total attempts including the first. 1 disables retrying.</param>
    public static async Task<T> ExecuteWithRetryAsync<T>(
        this IRateLimiter limiter,
        Func<CancellationToken, Task<T>> action,
        int attempts = 3,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);

        for (var attempt = 1;; attempt++)
        {
            try
            {
                return await limiter.ExecuteAsync(action, ct);
            }
            catch (Exception ex) when (attempt < attempts && IsTransient(ex) && !ct.IsCancellationRequested)
            {
                await Task.Delay(BaseDelay * Math.Pow(2, attempt - 1), ct);
            }
        }
    }

    /// <summary>
    ///     Whether a failure is worth another go: a connection that never established or died mid-flight. A
    ///     response that arrived and was rejected is the caller's to classify, not ours.
    /// </summary>
    private static bool IsTransient(Exception ex) => ex switch
    {
        // Covers a refused/reset connection and the TLS handshake EOF, whose IOException is the inner exception.
        HttpRequestException => true,
        IOException => true,
        SocketException => true,

        // An HttpClient timeout surfaces as a cancellation wrapping a TimeoutException. A cancellation the
        // caller asked for is excluded by the ct check at the catch site, so reaching here means it timed out.
        OperationCanceledException => true,
        _ => false
    };
}