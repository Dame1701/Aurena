// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Text;
using Albums.Plugin.Artwork.Sources;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// Each cover-art source is an adapter from one vendor's web API to "bytes or nothing". These pin what each
// promises its caller: the right image for the right artist, and null (never an exception) when the vendor has
// nothing or fails.
public sealed class CoverArtSourceTests
{
    private static readonly byte[] CoverBytes = [4, 5, 6];

    private static CoverArtQuery QueryFor(string album = "Dreams", string artist = "Fleetwood Mac",
        string? releaseId = null, string? groupId = null)
        => CoverArtQuery.For(album, artist, Path.Combine("pool", album), releaseId, groupId);

    [Fact]
    public async Task ITunes_PicksTheResultByTheRightArtist_NotTheFirst()
    {
        // Arrange
        var http = Http(request => request.RequestUri!.Host == "itunes.apple.com"
            ? Json("""
                   {"results":[
                     {"artistName":"Someone Else","artworkUrl100":"https://img.test/wrong/100x100.jpg"},
                     {"artistName":"Fleetwood Mac","artworkUrl100":"https://img.test/right/100x100.jpg"}]}
                   """)
            : Bytes(request.RequestUri!.AbsolutePath.Contains("right") ? CoverBytes : [0]));
        var sut = new ITunesCoverArtSource(http, Limiters(), NullLogger<ITunesCoverArtSource>.Instance);

        // Act
        var image = await sut.FindAsync(QueryFor(), CancellationToken.None);

        // Assert
        Assert.Equal(CoverBytes, image);
    }

    [Fact]
    public async Task ITunes_WhenSeveralResultsAndNoneByTheArtist_FindsNothing()
    {
        // Arrange
        var http = Http(_ => Json("""
                                  {"results":[
                                    {"artistName":"A","artworkUrl100":"https://img.test/a/100x100.jpg"},
                                    {"artistName":"B","artworkUrl100":"https://img.test/b/100x100.jpg"}]}
                                  """));
        var sut = new ITunesCoverArtSource(http, Limiters(), NullLogger<ITunesCoverArtSource>.Instance);

        // Act
        var image = await sut.FindAsync(QueryFor(), CancellationToken.None);

        // Assert
        Assert.Null(image);
    }

    [Fact]
    public async Task ITunes_WhenTheVendorAnswersAnError_FindsNothing()
    {
        // Arrange
        var sut = new ITunesCoverArtSource(Http(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
            Limiters(), NullLogger<ITunesCoverArtSource>.Instance);

        // Act
        var image = await sut.FindAsync(QueryFor(), CancellationToken.None);

        // Assert
        Assert.Null(image);
    }

    [Fact]
    public async Task ITunes_TreatsAmpersandAndAndAsTheSameArtist()
    {
        // Arrange
        var http = Http(request => request.RequestUri!.Host == "itunes.apple.com"
            ? Json("""
                   {"results":[
                     {"artistName":"Simon and Garfunkel","artworkUrl100":"https://img.test/x/100x100.jpg"},
                     {"artistName":"Other","artworkUrl100":"https://img.test/y/100x100.jpg"}]}
                   """)
            : Bytes(CoverBytes));
        var sut = new ITunesCoverArtSource(http, Limiters(), NullLogger<ITunesCoverArtSource>.Instance);

        // Act
        var image = await sut.FindAsync(QueryFor("Bookends", "Simon & Garfunkel"), CancellationToken.None);

        // Assert
        Assert.Equal(CoverBytes, image);
    }

    [Fact]
    public async Task Deezer_PicksTheResultByTheRightArtist()
    {
        // Arrange
        var http = Http(request => request.RequestUri!.Host == "api.deezer.com"
            ? Json("""
                   {"data":[
                     {"artist":{"name":"Nobody"},"cover_xl":"https://img.test/wrong.jpg"},
                     {"artist":{"name":"Fleetwood Mac"},"cover_xl":"https://img.test/right.jpg"}]}
                   """)
            : Bytes(request.RequestUri!.AbsolutePath.Contains("right") ? CoverBytes : [0]));
        var sut = new DeezerCoverArtSource(http, Limiters(), NullLogger<DeezerCoverArtSource>.Instance);

        // Act
        var image = await sut.FindAsync(QueryFor(), CancellationToken.None);

        // Assert
        Assert.Equal(CoverBytes, image);
    }

    [Fact]
    public async Task CoverArtArchive_PrefersTheReleaseOverItsGroup()
    {
        // Arrange
        var http = Http(request => Bytes(request.RequestUri!.AbsolutePath.StartsWith("/release/") ? CoverBytes : [0]));
        var sut = new CoverArtArchiveCoverArtSource(Archive(http));

        // Act
        var image = await sut.FindAsync(QueryFor(releaseId: "rel", groupId: "grp"), CancellationToken.None);

        // Assert
        Assert.Equal(CoverBytes, image);
    }

    [Fact]
    public async Task CoverArtArchive_WhenTheReleaseHasNoCover_FallsBackToItsGroup()
    {
        // Arrange
        var http = Http(request => request.RequestUri!.AbsolutePath.StartsWith("/release-group/")
            ? Bytes(CoverBytes)
            : new HttpResponseMessage(HttpStatusCode.NotFound));
        var sut = new CoverArtArchiveCoverArtSource(Archive(http));

        // Act
        var image = await sut.FindAsync(QueryFor(releaseId: "rel", groupId: "grp"), CancellationToken.None);

        // Assert
        Assert.Equal(CoverBytes, image);
    }

    [Fact]
    public async Task CoverArtArchive_WithNoMusicBrainzIds_AsksNothing()
    {
        // Arrange
        var asked = 0;
        var http = Http(_ =>
        {
            asked++;
            return Bytes(CoverBytes);
        });
        var sut = new CoverArtArchiveCoverArtSource(Archive(http));

        // Act
        var image = await sut.FindAsync(QueryFor(), CancellationToken.None);

        // Assert
        Assert.Null(image);
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task Folder_ReturnsTheImageBesideTheTracks_OrNothing()
    {
        // Arrange
        var directory = Path.Combine(Path.GetTempPath(), "aurena-foldercover-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var query = new CoverArtQuery(directory, null, null, []);
        try
        {
            var sut = new FolderCoverArtSource();
            Assert.Null(await sut.FindAsync(query, CancellationToken.None));

            // Act
            await File.WriteAllBytesAsync(Aurena.Core.FileTypes.CreateArtworkFilename(directory), CoverBytes);

            // Assert
            Assert.Equal(CoverBytes, await sut.FindAsync(query, CancellationToken.None));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Query_ListsEverySpellingOfAlbumAndArtist_IncludingTheFolderName()
    {
        // Act
        var query = CoverArtQuery.For("Rock & Roll", "Mac", Path.Combine("pool", "RnR"), "", null);

        // Assert
        Assert.Equal(
            [("Rock & Roll", "Mac"), ("Rock and Roll", "Mac"), ("RnR", "Mac")],
            query.NameCandidates.ToArray());
        Assert.Null(query.MbReleaseId);
    }

    private static CoverArtArchiveClient Archive(HttpClient http)
        => new(http, Limiters(), NullLogger<CoverArtArchiveClient>.Instance);

    private static IRateLimiterRegistry Limiters()
    {
        var registry = Substitute.For<IRateLimiterRegistry>();
        registry.Get(Arg.Any<string>()).Returns(new PassThroughRateLimiter());
        return registry;
    }

    private static HttpClient Http(Func<HttpRequestMessage, HttpResponseMessage> respond)
        => new(new StubHandler(respond));

    private static HttpResponseMessage Json(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Bytes(byte[] bytes)
        => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private sealed class PassThroughRateLimiter : IRateLimiter
    {
        public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
            => action(ct);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
