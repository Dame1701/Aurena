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

// MusicBrainzClient queries the MusicBrainz web service and projects its JSON into Aurena's release /
// recording models. Tests drive it behaviourally through a fake HttpMessageHandler: the parsing,
// genre ordering, artist-credit assembly, earliest-release selection and release de-duplication are
// asserted from the returned models. The client is given an unthrottled (zero-interval) rate limiter
// so the shared per-host pacing stays out of the way of the tests.
public sealed class MusicBrainzClientTests
{
    private readonly StringResponseHandler _handler = new(HttpStatusCode.OK, "{}");

    private MusicBrainzClient CreateClient()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_handler));
        var limiters = Substitute.For<IRateLimiterRegistry>();
        limiters.Get(Arg.Any<string>()).Returns(new MinIntervalRateLimiter(TimeSpan.Zero));
        return new MusicBrainzClient(factory, limiters, NullLogger<MusicBrainzClient>.Instance);
    }

    [Fact]
    public async Task GetReleaseGroupAsync_success_returnsDateAndGenresOrderedByCountDescending()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.OK, """
                                              {
                                                "first-release-date": "1979-09-14",
                                                "genres": [
                                                  { "name": "rock", "count": 5 },
                                                  { "name": "post-punk", "count": 12 }
                                                ]
                                              }
                                              """);
        var client = CreateClient();

        // Act
        var info = await client.GetReleaseGroupAsync("rg-1");

        // Assert
        Assert.NotNull(info);
        Assert.Equal("rg-1", info!.ReleaseGroupId);
        Assert.Equal("1979-09-14", info.FirstReleaseDate);
        Assert.Equal(new[]
        {
            "post-punk",
            "rock"
        }, info.Genres);
    }

    [Fact]
    public async Task GetReleaseGroupAsync_httpError_returnsNull()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.ServiceUnavailable, "down");
        var client = CreateClient();

        // Act
        var info = await client.GetReleaseGroupAsync("rg-1");

        // Assert
        Assert.Null(info);
    }

    [Fact]
    public async Task GetReleaseGroupViaReleaseAsync_success_returnsEmbeddedReleaseGroup()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.OK, """
                                              {
                                                "release-group": {
                                                  "id": "rg-99",
                                                  "first-release-date": "2003-01-01"
                                                }
                                              }
                                              """);
        var client = CreateClient();

        // Act
        var info = await client.GetReleaseGroupViaReleaseAsync("rel-1");

        // Assert
        Assert.NotNull(info);
        Assert.Equal("rg-99", info!.ReleaseGroupId);
        Assert.Equal("2003-01-01", info.FirstReleaseDate);
    }

    [Fact]
    public async Task GetReleaseGroupViaReleaseAsync_missingReleaseGroup_returnsNull()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.OK, """{ "release-group": null }""");
        var client = CreateClient();

        // Act
        var info = await client.GetReleaseGroupViaReleaseAsync("rel-1");

        // Assert
        Assert.Null(info);
    }

    [Fact]
    public async Task SearchRecordingsAsync_blankTitleAndArtist_returnsEmptyAndMakesNoRequest()
    {
        // Arrange
        var client = CreateClient();

        // Act
        var candidates = await client.SearchRecordingsAsync("  ", "  ");

        // Assert
        Assert.Empty(candidates);
        Assert.Equal(0, _handler.RequestCount);
    }

    [Fact]
    public async Task SearchRecordingsAsync_dedupesReleasesByIdAcrossRecordings()
    {
        // Arrange — two recordings reference the same release "shared"; only one candidate should
        // survive, plus the distinct "other" release.
        _handler.Configure(HttpStatusCode.OK, """
                                              {
                                                "recordings": [
                                                  {
                                                    "artist-credit": [ { "artist": { "name": "Artist" } } ],
                                                    "releases": [
                                                      { "id": "shared", "title": "Album One" },
                                                      { "id": "other",  "title": "Album Two" }
                                                    ]
                                                  },
                                                  {
                                                    "artist-credit": [ { "artist": { "name": "Artist" } } ],
                                                    "releases": [
                                                      { "id": "shared", "title": "Album One (dup)" }
                                                    ]
                                                  }
                                                ]
                                              }
                                              """);
        var client = CreateClient();

        // Act
        var candidates = await client.SearchRecordingsAsync("Song", "Artist");

        // Assert
        Assert.Equal(new[]
        {
            "shared",
            "other"
        }, candidates.Select(c => c.MbReleaseId));
        Assert.Equal("Album One", candidates[0].ReleaseName);
    }

    [Fact]
    public async Task GetRecordingAsync_buildsArtistCreditAndPicksEarliestRelease()
    {
        // Arrange — two releases; the earlier one ("Debut", 1999) supplies the album/year/track number.
        _handler.Configure(HttpStatusCode.OK, """
                                              {
                                                "title": "The Song",
                                                "artist-credit": [
                                                  { "artist": { "name": "Foo" }, "joinphrase": " & " },
                                                  { "artist": { "name": "Bar" } }
                                                ],
                                                "genres": [
                                                  { "name": "pop",  "count": 3 },
                                                  { "name": "indie", "count": 9 }
                                                ],
                                                "releases": [
                                                  {
                                                    "id": "rel-later", "title": "Later", "date": "2005",
                                                    "media": [ { "position": 1, "track-count": 11, "tracks": [ { "number": "7" } ] } ]
                                                  },
                                                  {
                                                    "id": "rel-debut", "title": "Debut", "date": "1999",
                                                    "media": [ { "position": 1, "track-count": 10, "tracks": [ { "number": "3" } ] } ]
                                                  }
                                                ]
                                              }
                                              """);
        var client = CreateClient();

        // Act
        var recording = await client.GetRecordingAsync("rec-1", 0.82);

        // Assert
        Assert.NotNull(recording);
        Assert.Equal("rec-1", recording!.MbRecordingId);
        Assert.Equal("The Song", recording.Title);
        Assert.Equal("Foo & Bar", recording.Artist);
        Assert.Equal("Debut", recording.Album);
        Assert.Equal(1999u, recording.Year);
        Assert.Equal(3, recording.TrackNumber);
        Assert.Equal(0.82, recording.Confidence);
        Assert.Equal(new[]
        {
            "indie",
            "pop"
        }, recording.Genres);
        Assert.Equal(2, recording.ReleaseCandidates.Count);
    }

    [Fact]
    public async Task GetRecordingAsync_httpError_returnsNull()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.NotFound, "missing");
        var client = CreateClient();

        // Act
        var recording = await client.GetRecordingAsync("rec-1", 0.5);

        // Assert
        Assert.Null(recording);
    }

    [Fact]
    public async Task GetRecordingAsync_serverError_throwsUnavailableRatherThanReportingNoSuchRecording()
    {
        // Arrange
        _handler.Configure(HttpStatusCode.ServiceUnavailable, "try later");
        var client = CreateClient();

        // Act / Assert
        await Assert.ThrowsAsync<MusicBrainzUnavailableException>(() => client.GetRecordingAsync("rec-1", 0.5));
    }

    private sealed class StringResponseHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        private string _body = body;
        private HttpStatusCode _status = status;

        public int RequestCount { get; private set; }

        public void Configure(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body)
            });
        }
    }
}