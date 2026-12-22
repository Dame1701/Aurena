// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using Albums.Plugin.Metadata;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// AcoustIdClient POSTs a fingerprint + duration to the AcoustID lookup API and turns the JSON response
// into a score-ordered list of MusicBrainz recording matches. Tests drive it behaviourally: a fake
// HttpMessageHandler supplies the response (and captures the outgoing form), and the returned matches /
// ordering / filtering are asserted. No HTTP is expected when the API key is missing.
public sealed class AcoustIdClientTests
{
    private readonly StringResponseHandler _handler = new(HttpStatusCode.OK, "{}");

    private AcoustIdClient CreateClient()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_handler));
        return new AcoustIdClient(factory, UnthrottledRateLimiters(), NullLogger<AcoustIdClient>.Instance);
    }

    private static IRateLimiterRegistry UnthrottledRateLimiters()
    {
        var registry = Substitute.For<IRateLimiterRegistry>();
        registry.Get(Arg.Any<string>()).Returns(new MinIntervalRateLimiter(TimeSpan.Zero));
        return registry;
    }

    [Fact]
    public async Task LookupAsync_blankApiKey_returnsEmptyAndMakesNoRequest()
    {
        // Arrange
        var client = CreateClient();

        // Act
        var matches = await client.LookupAsync("   ", "FINGERPRINT", 215);

        // Assert
        Assert.Empty(matches);
        Assert.Equal(0, _handler.RequestCount);
    }

    [Fact]
    public async Task LookupAsync_httpError_returnsEmpty()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.InternalServerError, "boom");
        var client = CreateClient();

        // Act
        var matches = await client.LookupAsync("key", "FINGERPRINT", 215);

        // Assert
        Assert.Empty(matches);
    }

    [Fact]
    public async Task LookupAsync_statusNotOk_returnsEmpty()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.OK, """{"status":"error","error":{"message":"bad key"}}""");
        var client = CreateClient();

        // Act
        var matches = await client.LookupAsync("key", "FINGERPRINT", 215);

        // Assert
        Assert.Empty(matches);
    }

    [Fact]
    public async Task LookupAsync_success_returnsMatchesOrderedByScoreDescendingWithEmptyIdsFiltered()
    {
        // Arrange — a low-score result, a high-score result carrying a blank id to filter, and a
        // result with no recordings to ignore.
        _handler.Configure(HttpStatusCode.OK, """
                                              {
                                                "status": "ok",
                                                "results": [
                                                  { "score": 0.70, "recordings": [ { "id": "rec-low" } ] },
                                                  { "score": 0.95, "recordings": [ { "id": "rec-high" }, { "id": "" } ] },
                                                  { "score": 0.85, "recordings": [] }
                                                ]
                                              }
                                              """);
        var client = CreateClient();

        // Act
        var matches = await client.LookupAsync("key", "FINGERPRINT", 215);

        // Assert
        Assert.Collection(matches,
            m => Assert.Equal(("rec-high", 0.95), (m.MbRecordingId, m.Score)),
            m => Assert.Equal(("rec-low", 0.70), (m.MbRecordingId, m.Score)));
    }

    [Fact]
    public async Task LookupAsync_postsTrimmedKeyFingerprintAndTruncatedDuration()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.OK, """{"status":"ok","results":[]}""");
        var client = CreateClient();

        // Act
        await client.LookupAsync("  my-key  ", "ABC123", 215.9);

        // Assert — the request carries the API contract AcoustID expects.
        var form = _handler.LastRequestBody!;
        Assert.Contains("client=my-key", form);
        Assert.Contains("fingerprint=ABC123", form);
        Assert.Contains("duration=215", form);
        Assert.Contains("meta=recordings", form);
    }

    private sealed class StringResponseHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        private string _body = body;
        private HttpStatusCode _status = status;

        public int RequestCount { get; private set; }
        public string? LastRequestBody { get; private set; }

        public void Configure(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            if (request.Content != null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body)
            };
        }
    }
}