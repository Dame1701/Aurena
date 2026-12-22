// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using Aurena.Core.Services.RateLimiting;
using Scrobbling.Plugin.Scrobbling;

namespace Scrobbling.Plugin.Tests;

/// <summary>Captures every enqueued listen so the eligibility tracker's decisions can be asserted.</summary>
internal sealed class FakeScrobbleQueue : IScrobbleQueue
{
    public List<Listen> Enqueued { get; } = [];

    public Task EnqueueAsync(Listen listen, CancellationToken ct)
    {
        Enqueued.Add(listen);
        return Task.CompletedTask;
    }
}

/// <summary>A <see cref="TimeProvider" /> whose clock the test drives explicitly.</summary>
internal sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
{
    public DateTime UtcNow { get; set; } = utcNow;

    public override DateTimeOffset GetUtcNow() => new(UtcNow, TimeSpan.Zero);
}

/// <summary>An <see cref="IScrobbler" /> that returns a scripted outcome and records what it was asked to send.</summary>
internal sealed class FakeScrobbler(string target = ScrobbleTargets.ListenBrainz) : IScrobbler
{

    public ScrobbleResult SubmitResult { get; set; } = ScrobbleResult.Submitted;

    public List<Listen> Submitted { get; } = [];
    public string Target { get; } = target;

    public bool IsActive { get; set; } = true;

    public Task<ScrobbleResult> SubmitListenAsync(Listen listen, CancellationToken ct)
    {
        Submitted.Add(listen);
        return Task.FromResult(SubmitResult);
    }

    public Task UpdatePlayingNowAsync(Listen listen, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Captures the last request and returns a scripted response, so scrobbler HTTP can be asserted offline.</summary>
internal sealed class FakeHttpMessageHandler(
    Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    public string? LastBody { get; private set; }

    public int CallCount { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        CallCount++;
        LastRequest = request;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return respond(request, LastBody ?? string.Empty);
    }

    public static FakeHttpMessageHandler WithStatus(HttpStatusCode status, string body = "")
        => new((_, _) => new HttpResponseMessage(status)
        {
            Content = new StringContent(body)
        });
}

/// <summary>Hands out one <see cref="HttpClient" /> over a fixed handler regardless of the requested name.</summary>
internal sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, false);
}

/// <summary>Runs the action immediately with no pacing, so tests don't wait on real intervals.</summary>
internal sealed class PassThroughRateLimiters : IRateLimiterRegistry, IRateLimiter
{

    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
        => action(ct);
    public IRateLimiter Get(string key) => this;
}