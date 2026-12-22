// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Sockets;
using Aurena.Core.Services.RateLimiting;

namespace Aurena.Tests.Core.RateLimiting;

// ExecuteWithRetryAsync retries the transport failures these third-party APIs produce sporadically —
// MusicBrainz dropping a TLS handshake cost a whole CD rip its metadata, ripping it as "Unknown Album".
// These pin what is retried, what is not, and the property the design turns on: every attempt goes back
// through the limiter, so retries stay inside the service's per-IP budget instead of bursting past it.
public sealed class RateLimiterRetryExtensionsTests
{
    private static readonly HttpRequestException TlsDrop =
        new("The SSL connection could not be established.",
            new IOException("Received an unexpected EOF or 0 bytes from the transport stream."));

    [Fact]
    public async Task ExecuteWithRetryAsync_succeedsOnASecondAttempt_afterATransientDrop()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;

        var result = await limiter.ExecuteWithRetryAsync(_ =>
            ++attempts == 1 ? Task.FromException<string>(TlsDrop) : Task.FromResult("payload"));

        Assert.Equal("payload", result);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task ExecuteWithRetryAsync_givesUpAfterTheAttemptLimit_andRethrowsTheLastFailure()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() =>
            limiter.ExecuteWithRetryAsync<string>(_ =>
            {
                attempts++;
                return Task.FromException<string>(TlsDrop);
            }));

        Assert.Same(TlsDrop, thrown);
        Assert.Equal(3, attempts);
    }

    // The whole reason retry lives as an extension over the limiter rather than a loop inside the caller's
    // delegate: a retry is another request against the same budget, so it has to be paced like one. A loop
    // inside ExecuteAsync would fire them back-to-back while holding the gate.
    [Fact]
    public async Task ExecuteWithRetryAsync_pacesEachRetry_throughTheLimiter()
    {
        var interval = TimeSpan.FromMilliseconds(200);
        var limiter = new MinIntervalRateLimiter(interval);
        var startedAt = new List<DateTime>();

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            limiter.ExecuteWithRetryAsync<string>(_ =>
            {
                startedAt.Add(DateTime.UtcNow);
                return Task.FromException<string>(TlsDrop);
            }));

        Assert.Equal(3, startedAt.Count);
        for (var i = 1; i < startedAt.Count; i++)
        {
            var gap = startedAt[i] - startedAt[i - 1];
            Assert.True(gap >= interval - TimeSpan.FromMilliseconds(50),
                $"retry {i} started only {gap.TotalMilliseconds}ms after the previous attempt");
        }
    }

    // A response that arrived and was rejected is the caller's classification, not a transport fault. The
    // disc lookup parses outside the delegate precisely so "not in the database" fails once, not three times.
    [Fact]
    public async Task ExecuteWithRetryAsync_doesNotRetry_aNonTransientFailure()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            limiter.ExecuteWithRetryAsync<string>(_ =>
            {
                attempts++;
                throw new InvalidOperationException("Disc not found in MusicBrainz database.");
            }));

        Assert.Equal(1, attempts);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(SocketException))]
    public async Task ExecuteWithRetryAsync_retriesEveryTransportFailureShape(Type exceptionType)
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;

        var result = await limiter.ExecuteWithRetryAsync(_ =>
        {
            if (++attempts == 1)
            {
                throw (Exception)Activator.CreateInstance(exceptionType)!;
            }

            return Task.FromResult("payload");
        });

        Assert.Equal("payload", result);
        Assert.Equal(2, attempts);
    }

    // A caller who cancels means it: their token must end the operation immediately, not buy three more
    // attempts. Only a timeout the caller did not ask for counts as transient.
    [Fact]
    public async Task ExecuteWithRetryAsync_doesNotRetry_whenTheCallerCancels()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            limiter.ExecuteWithRetryAsync<string>(_ =>
            {
                attempts++;
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }, ct: cts.Token));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task ExecuteWithRetryAsync_withASingleAttempt_doesNotRetryAtAll()
    {
        var limiter = new MinIntervalRateLimiter(TimeSpan.Zero);
        var attempts = 0;

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            limiter.ExecuteWithRetryAsync<string>(_ =>
            {
                attempts++;
                return Task.FromException<string>(TlsDrop);
            }, 1));

        Assert.Equal(1, attempts);
    }
}