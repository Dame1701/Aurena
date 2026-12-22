// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Albums.Plugin.Data.Models;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Metadata;

internal interface IMusicBrainzClient
{
    Task<MusicBrainzRecording?> GetRecordingAsync(string mbRecordingId, double confidence,
        CancellationToken ct = default);

    Task<ReleaseGroupInfo?> GetReleaseGroupAsync(string releaseGroupId, CancellationToken ct = default);
    Task<ReleaseGroupInfo?> GetReleaseGroupViaReleaseAsync(string releaseId, CancellationToken ct = default);

    Task<IReadOnlyList<ReleaseCandidate>> SearchRecordingsAsync(string title, string artist,
        CancellationToken ct = default);
}

internal class MusicBrainzClient(
    IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ILogger<MusicBrainzClient> logger)
    : IMusicBrainzClient
{
    private const int ResultLimit = 200;

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    public async Task<MusicBrainzRecording?> GetRecordingAsync(
        string mbRecordingId, double confidence, CancellationToken ct = default)
    {
        var url =
            $"https://musicbrainz.org/ws/2/recording/{mbRecordingId}" +
            $"?inc=artist-credits+releases+release-groups+media+genres&fmt=json&limit={ResultLimit}";

        try
        {
            using var response = await GetAsync(url, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();

            var recording = await response.Content.ReadFromJsonAsync(
                MusicBrainzJsonContext.Default.MbRecordingResponseDto, ct);
            if (recording == null)
            {
                return null;
            }

            var artist = BuildArtistCredit(recording.ArtistCredit);
            var genres = ParseGenres(recording.Genres, recording.ArtistCredit);
            var release = ExtractReleaseInfo(recording.Releases, artist);

            return new MusicBrainzRecording(
                mbRecordingId, recording.Title, artist, release.Album, release.Year, release.TrackNumber,
                confidence, release.Candidates, genres);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz recording lookup failed for '{Id}'", mbRecordingId);
            throw new MusicBrainzUnavailableException($"MusicBrainz recording lookup failed for '{mbRecordingId}'.", ex);
        }
    }

    public async Task<ReleaseGroupInfo?> GetReleaseGroupAsync(
        string releaseGroupId, CancellationToken ct = default)
    {
        var url = $"https://musicbrainz.org/ws/2/release-group/{releaseGroupId}?inc=genres&fmt=json";

        try
        {
            using var response = await GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var rg = await response.Content.ReadFromJsonAsync(
                MusicBrainzJsonContext.Default.MbReleaseGroupApiResponseDto, ct);
            if (rg == null)
            {
                return null;
            }

            var genres = ParseGenres(rg.Genres, null);

            logger.LogDebug("Release-group {Id}: {Count} genre(s) — {Names}",
                releaseGroupId, genres.Count, string.Join(", ", genres));

            return new ReleaseGroupInfo(releaseGroupId, rg.FirstReleaseDate ?? string.Empty, genres);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MusicBrainz release-group lookup failed for '{Id}'", releaseGroupId);
            return null;
        }
    }

    public async Task<ReleaseGroupInfo?> GetReleaseGroupViaReleaseAsync(
        string releaseId, CancellationToken ct = default)
    {
        var url = $"https://musicbrainz.org/ws/2/release/{releaseId}?inc=release-groups&fmt=json";

        try
        {
            using var response = await GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var release = await response.Content.ReadFromJsonAsync(
                MusicBrainzJsonContext.Default.MbReleaseApiResponseDto, ct);
            var rg = release?.ReleaseGroup;
            if (rg == null || string.IsNullOrEmpty(rg.Id))
            {
                return null;
            }

            return new ReleaseGroupInfo(rg.Id, rg.FirstReleaseDate ?? string.Empty, []);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MusicBrainz release lookup failed for '{Id}'", releaseId);
            return null;
        }
    }

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchRecordingsAsync(
        string title, string artist, CancellationToken ct = default)
    {
        var parts = new[]
            {
                ("recording", title),
                ("artist", artist)
            }
            .Where(p => !string.IsNullOrWhiteSpace(p.Item2))
            .Select(p => $"{p.Item1}:\"{EscapeLucene(p.Item2)}\"")
            .ToList();

        if (parts.Count == 0)
        {
            return [];
        }

        var query = Uri.EscapeDataString(string.Join(" AND ", parts));
        var url = $"https://musicbrainz.org/ws/2/recording?query={query}&limit={ResultLimit}&fmt=json";

        try
        {
            using var response = await GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                return [];
            }

            var searchResult = await response.Content.ReadFromJsonAsync(
                MusicBrainzJsonContext.Default.MbRecordingSearchResponseDto, ct);
            if (searchResult?.Recordings == null)
            {
                return [];
            }

            var seen = new HashSet<string>();
            var releases = new List<ReleaseCandidate>();

            foreach (var rec in searchResult.Recordings)
            {
                var recArtist = BuildArtistCredit(rec.ArtistCredit);
                if (string.IsNullOrEmpty(recArtist))
                {
                    recArtist = artist;
                }

                foreach (var release in rec.Releases ?? [])
                {
                    if (string.IsNullOrEmpty(release.Id) || !seen.Add(release.Id))
                    {
                        continue;
                    }

                    releases.Add(ParseReleaseCandidate(release, recArtist));
                }
            }

            return releases;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz search failed for '{Title}' / '{Artist}'", title, artist);
            return [];
        }
    }

    private Task<HttpResponseMessage> GetAsync(string url, CancellationToken ct)
    {
        return rateLimiters.Get(WellKnownRateLimits.MusicBrainz.Key).ExecuteAsync(token =>
        {
            var client = httpClientFactory.CreateClient("MusicBrainz");
            return client.GetAsync(url, token);
        }, ct);
    }

    private static string BuildArtistCredit(List<MbArtistCreditDto>? credits)
    {
        if (credits == null)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (var credit in credits)
        {
            if (!string.IsNullOrEmpty(credit.Artist?.Name))
            {
                parts.Add(credit.Artist.Name);
            }

            if (!string.IsNullOrEmpty(credit.JoinPhrase))
            {
                parts.Add(credit.JoinPhrase);
            }
        }

        return string.Concat(parts);
    }

    private static IReadOnlyList<string> ParseGenres(List<MbGenreDto>? genres, List<MbArtistCreditDto>? artistCredits)
    {
        var pairs = ExtractGenrePairs(genres);

        if (pairs.Count == 0 && artistCredits != null)
        {
            foreach (var credit in artistCredits)
            {
                if (credit.Artist != null)
                {
                    pairs.AddRange(ExtractGenrePairs(credit.Artist.Genres));
                }
            }
        }

        return pairs
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Sum(p => p.Count))
            .Select(g => g.Key)
            .ToList();
    }

    private static List<(string Name, int Count)> ExtractGenrePairs(List<MbGenreDto>? genres)
    {
        return (genres ?? [])
            .Where(g => !string.IsNullOrEmpty(g.Name))
            .Select(g => (g.Name, g.Count))
            .ToList();
    }

    private static ExtractedRelease ExtractReleaseInfo(List<MbReleaseDto>? releases, string artist)
    {
        if (releases == null || releases.Count == 0)
        {
            return new ExtractedRelease(string.Empty, 0, 0, []);
        }

        var sorted = releases.OrderBy(r => r.Date ?? "9999").ToList();

        var bestAlbum = string.Empty;
        uint bestYear = 0;
        var bestTrackNumber = 0;
        var candidates = new List<ReleaseCandidate>();

        foreach (var release in sorted)
        {
            var candidate = ParseReleaseCandidate(release, artist);
            candidates.Add(candidate);

            if (string.IsNullOrEmpty(bestAlbum) && !string.IsNullOrEmpty(candidate.ReleaseName))
            {
                bestAlbum = candidate.ReleaseName;
                bestTrackNumber = candidate.TrackNumber;
                bestYear = ReleaseDate.YearOf(candidate.ReleaseDate);
            }
        }

        return new ExtractedRelease(bestAlbum, bestYear, bestTrackNumber, candidates);
    }

    private static ReleaseCandidate ParseReleaseCandidate(MbReleaseDto releaseDto, string fallbackArtist)
    {
        var mbReleaseGroupId = string.Empty;
        var primaryType = ReleaseGroupPrimaryType.Unknown;
        List<ReleaseGroupSecondaryType> secondaryTypes = [];
        var rgFirstReleaseDate = string.Empty;

        if (releaseDto.ReleaseGroup is { } rg)
        {
            mbReleaseGroupId = rg.Id ?? string.Empty;
            primaryType = ReleaseGroupTypeParser.ParsePrimaryType(rg.PrimaryType ?? string.Empty);
            rgFirstReleaseDate = rg.FirstReleaseDate ?? string.Empty;
            secondaryTypes = (rg.SecondaryTypes ?? [])
                .Select(ReleaseGroupTypeParser.ParseSecondaryType)
                .Where(t => t != ReleaseGroupSecondaryType.Unknown)
                .ToList();
        }

        var trackNumber = 0;
        var discNumber = 1;
        var totalTracks = 0;

        foreach (var medium in releaseDto.Media ?? [])
        {
            var firstTrack = medium.Tracks?.FirstOrDefault();
            if (firstTrack == null)
            {
                continue;
            }

            discNumber = medium.Position ?? 1;
            totalTracks = medium.TrackCount;
            if (int.TryParse(firstTrack.Number, out var n))
            {
                trackNumber = n;
            }

            break;
        }

        var artistName = BuildArtistCredit(releaseDto.ArtistCredit);
        if (string.IsNullOrEmpty(artistName))
        {
            artistName = fallbackArtist;
        }

        return new ReleaseCandidate(
            releaseDto.Id ?? string.Empty,
            releaseDto.Title ?? string.Empty, artistName,
            trackNumber,
            discNumber,
            totalTracks,
            releaseDto.Date ?? string.Empty,
            releaseDto.Status ?? string.Empty,
            releaseDto.Country ?? string.Empty,
            mbReleaseGroupId,
            primaryType,
            secondaryTypes,
            rgFirstReleaseDate);
    }

    private static string EscapeLucene(string s)
        => s.Replace("\\", @"\\").Replace("\"", "\\\"");

    private sealed record ExtractedRelease(
        string Album,
        uint Year,
        int TrackNumber,
        IReadOnlyList<ReleaseCandidate> Candidates);

    internal sealed record MbGenreDto(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("count")] int Count);

    internal sealed record MbArtistDto(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("genres")] List<MbGenreDto>? Genres);

    internal sealed record MbArtistCreditDto(
        [property: JsonPropertyName("artist")] MbArtistDto? Artist,
        [property: JsonPropertyName("joinphrase")]
        string? JoinPhrase);

    internal sealed record MbTrackDto(
        [property: JsonPropertyName("number")] string? Number);

    internal sealed record MbMediumDto(
        [property: JsonPropertyName("position")]
        int? Position,
        [property: JsonPropertyName("track-count")]
        int TrackCount,
        [property: JsonPropertyName("tracks")] List<MbTrackDto>? Tracks);

    internal sealed record MbReleaseGroupEmbedDto(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("primary-type")]
        string? PrimaryType,
        [property: JsonPropertyName("secondary-types")]
        List<string>? SecondaryTypes,
        [property: JsonPropertyName("first-release-date")]
        string? FirstReleaseDate);

    internal sealed record MbReleaseDto(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("country")]
        string? Country,
        [property: JsonPropertyName("date")] string? Date,
        [property: JsonPropertyName("artist-credit")]
        List<MbArtistCreditDto>? ArtistCredit,
        [property: JsonPropertyName("release-group")]
        MbReleaseGroupEmbedDto? ReleaseGroup,
        [property: JsonPropertyName("media")] List<MbMediumDto>? Media);

    internal sealed record MbRecordingResponseDto(
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("artist-credit")]
        List<MbArtistCreditDto>? ArtistCredit,
        [property: JsonPropertyName("genres")] List<MbGenreDto>? Genres,
        [property: JsonPropertyName("releases")]
        List<MbReleaseDto>? Releases);

    internal sealed record MbReleaseGroupApiResponseDto(
        [property: JsonPropertyName("first-release-date")]
        string? FirstReleaseDate,
        [property: JsonPropertyName("genres")] List<MbGenreDto>? Genres);

    internal sealed record MbReleaseApiResponseDto(
        [property: JsonPropertyName("release-group")]
        MbReleaseGroupEmbedDto? ReleaseGroup);

    internal sealed record MbRecordingSearchResponseDto(
        [property: JsonPropertyName("recordings")]
        List<MbRecordingSearchResultDto>? Recordings);

    internal sealed record MbRecordingSearchResultDto(
        [property: JsonPropertyName("artist-credit")]
        List<MbArtistCreditDto>? ArtistCredit,
        [property: JsonPropertyName("releases")]
        List<MbReleaseDto>? Releases);
}

internal record ReleaseGroupInfo(
    string ReleaseGroupId,
    string FirstReleaseDate,
    IReadOnlyList<string> Genres);

[JsonSerializable(typeof(MusicBrainzClient.MbRecordingResponseDto))]
[JsonSerializable(typeof(MusicBrainzClient.MbReleaseGroupApiResponseDto))]
[JsonSerializable(typeof(MusicBrainzClient.MbReleaseApiResponseDto))]
[JsonSerializable(typeof(MusicBrainzClient.MbRecordingSearchResponseDto))]
internal partial class MusicBrainzJsonContext : JsonSerializerContext;