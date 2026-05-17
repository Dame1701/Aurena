// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Data.Models;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

/// <summary>
/// Low-level MusicBrainz API client. Handles HTTP, rate-limiting (≤1 req/s),
/// and JSON parsing. Does not cache — callers are responsible for caching.
/// </summary>
public class MusicBrainzClient(IHttpClientFactory httpClientFactory, ILogger<MusicBrainzClient> logger)
{
    private const int ResultLimit = 200;
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(1100);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>
    /// Fetches a recording by its MusicBrainz recording ID.
    /// Returns null if the recording is not found or the call fails.
    /// </summary>
    public async Task<MusicBrainzRecording?> GetRecordingAsync(
        string mbRecordingId, double confidence, CancellationToken ct = default)
    {
        var url = $"https://musicbrainz.org/ws/2/recording/{mbRecordingId}" +
                  $"?inc=artist-credits+releases+release-groups+media+genres&fmt=json&limit={ResultLimit}";

        try
        {
            using var response = await GetAsync(url, ct);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            var title = root.GetProperty("title").GetString() ?? string.Empty;
            var artist = root.TryGetProperty("artist-credit", out var credits)
                ? BuildArtistCredit(credits)
                : string.Empty;
            var genres = ParseGenres(root);
            var (album, year, trackNumber, releaseCandidates) = ExtractReleaseInfo(root, artist);

            return new MusicBrainzRecording(
                mbRecordingId, title, artist, album, year, trackNumber,
                confidence, releaseCandidates, genres);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz recording lookup failed for '{Id}'", mbRecordingId);
            return null;
        }
    }

    /// <summary>
    /// Fetches genres and the first release date for a release group.
    /// Returns null if the release group is not found or the call fails.
    /// </summary>
    public async Task<MbReleaseGroupInfo?> GetReleaseGroupAsync(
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

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            var date = root.TryGetProperty("first-release-date", out var dateEl)
                ? dateEl.GetString() ?? string.Empty
                : string.Empty;
            var genres = ParseGenres(root);

            logger.LogDebug("Release-group {Id}: {Count} genre(s) — {Names}",
                releaseGroupId, genres.Count, string.Join(", ", genres));

            return new MbReleaseGroupInfo(releaseGroupId, date, genres);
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

    /// <summary>
    /// Fetches the release-group info embedded in a specific release.
    /// Useful as a fallback when the release-group ID is not yet known.
    /// Returns null if the release is not found or the call fails.
    /// </summary>
    public async Task<MbReleaseGroupInfo?> GetReleaseGroupViaReleaseAsync(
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

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("release-group", out var rg))
            {
                return null;
            }

            var rgId = rg.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrEmpty(rgId))
            {
                return null;
            }

            var date = rg.TryGetProperty("first-release-date", out var dateEl)
                ? dateEl.GetString() ?? string.Empty
                : string.Empty;

            // The release endpoint doesn't include genres — caller should follow up
            // with GetReleaseGroupAsync if genres are needed.
            return new MbReleaseGroupInfo(rgId, date, []);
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

    /// <summary>
    /// Searches MusicBrainz for recordings matching a title and/or artist,
    /// returning all release candidates found across all matching recordings.
    /// </summary>
    public async Task<IReadOnlyList<ReleaseCandidate>> SearchRecordingsAsync(
        string title, string artist, CancellationToken ct = default)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(title))
        {
            parts.Add($"recording:\"{EscapeLucene(title)}\"");
        }

        if (!string.IsNullOrWhiteSpace(artist))
        {
            parts.Add($"artist:\"{EscapeLucene(artist)}\"");
        }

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

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("recordings", out var recordings))
            {
                return [];
            }

            var seen = new HashSet<string>();
            var releases = new List<ReleaseCandidate>();

            foreach (var rec in recordings.EnumerateArray())
            {
                if (!rec.TryGetProperty("releases", out var recReleases))
                {
                    continue;
                }

                // Use artist from the recording when the release doesn't have one
                var recArtist = rec.TryGetProperty("artist-credit", out var recCredits)
                    ? BuildArtistCredit(recCredits)
                    : artist;

                foreach (var release in recReleases.EnumerateArray())
                {
                    var releaseId = release.TryGetProperty("id", out var idEl)
                        ? idEl.GetString() ?? string.Empty
                        : string.Empty;
                    if (string.IsNullOrEmpty(releaseId) || !seen.Add(releaseId))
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

    // -------------------------------------------------------------------------
    // HTTP
    // -------------------------------------------------------------------------

    // Holds the gate for the full duration of the HTTP call so no second request
    // can start until the first completes and the minimum interval has elapsed.
    private async Task<HttpResponseMessage> GetAsync(string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var elapsed = DateTime.UtcNow - _lastRequest;
            var wait = MinInterval - elapsed;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct);
            }

            var client = httpClientFactory.CreateClient("MusicBrainz");
            var response = await client.GetAsync(url, ct);
            _lastRequest = DateTime.UtcNow;
            return response;
        }
        finally
        {
            _gate.Release();
        }
    }

    // -------------------------------------------------------------------------
    // Parsing helpers
    // -------------------------------------------------------------------------

    private static string BuildArtistCredit(JsonElement credits)
    {
        var parts = new List<string>();
        foreach (var credit in credits.EnumerateArray())
        {
            if (credit.TryGetProperty("artist", out var a))
            {
                var name = a.GetProperty("name").GetString();
                if (!string.IsNullOrEmpty(name))
                {
                    parts.Add(name);
                }
            }

            if (credit.TryGetProperty("joinphrase", out var join))
            {
                var phrase = join.GetString();
                if (!string.IsNullOrEmpty(phrase))
                {
                    parts.Add(phrase);
                }
            }
        }

        return string.Concat(parts);
    }

    // MusicBrainz often has genres only on the artist entity, not on the recording or
    // release-group itself. Parse entity-level genres first; if empty, collect from
    // all artist-credit artists.
    private static IReadOnlyList<string> ParseGenres(JsonElement root)
    {
        var pairs = ExtractGenrePairs(root);

        if (pairs.Count == 0 && root.TryGetProperty("artist-credit", out var credits))
        {
            foreach (var credit in credits.EnumerateArray())
            {
                if (credit.TryGetProperty("artist", out var a))
                {
                    pairs.AddRange(ExtractGenrePairs(a));
                }
            }
        }

        return pairs
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Sum(p => p.Count))
            .Select(g => g.Key)
            .ToList();
    }

    private static List<(string Name, int Count)> ExtractGenrePairs(JsonElement element)
    {
        if (!element.TryGetProperty("genres", out var genresEl))
        {
            return [];
        }

        return genresEl.EnumerateArray()
            .Select(g => (
                Name: g.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty,
                Count: g.TryGetProperty("count", out var c) ? c.GetInt32() : 0))
            .Where(p => !string.IsNullOrEmpty(p.Name))
            .ToList();
    }

    private static (string Album, uint Year, int TrackNumber, IReadOnlyList<ReleaseCandidate> Candidates)
        ExtractReleaseInfo(JsonElement root, string artist)
    {
        if (!root.TryGetProperty("releases", out var releases))
        {
            return (string.Empty, 0, 0, []);
        }

        // Prefer the earliest-dated release — that's typically the original album rather than
        // a remaster, compilation, or regional edition. Releases with no date sort to the end.
        var sorted = releases.EnumerateArray()
            .OrderBy(r => r.TryGetProperty("date", out var d) ? d.GetString() ?? "9999" : "9999")
            .ToList();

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
                if (candidate.ReleaseDate.Length >= 4 && uint.TryParse(candidate.ReleaseDate[..4], out var y))
                {
                    bestYear = y;
                }
            }
        }

        return (bestAlbum, bestYear, bestTrackNumber, candidates);
    }

    private static ReleaseCandidate ParseReleaseCandidate(JsonElement release, string fallbackArtist)
    {
        var mbReleaseId = release.TryGetProperty("id", out var idEl)
            ? idEl.GetString() ?? string.Empty
            : string.Empty;
        var releaseName = release.TryGetProperty("title", out var titleEl)
            ? titleEl.GetString() ?? string.Empty
            : string.Empty;
        var status = release.TryGetProperty("status", out var statusEl)
            ? statusEl.GetString() ?? string.Empty
            : string.Empty;
        var country = release.TryGetProperty("country", out var countryEl)
            ? countryEl.GetString() ?? string.Empty
            : string.Empty;
        var releaseDate = release.TryGetProperty("date", out var dateEl)
            ? dateEl.GetString() ?? string.Empty
            : string.Empty;

        var mbReleaseGroupId = string.Empty;
        var primaryType = ReleaseGroupPrimaryType.Unknown;
        List<ReleaseGroupSecondaryType> secondaryTypes = [];
        var rgFirstReleaseDate = string.Empty;

        if (release.TryGetProperty("release-group", out var rg))
        {
            mbReleaseGroupId = rg.TryGetProperty("id", out var rgIdEl)
                ? rgIdEl.GetString() ?? string.Empty
                : string.Empty;
            primaryType = ReleaseGroupTypeParser.ParsePrimaryType(
                rg.TryGetProperty("primary-type", out var ptEl) ? ptEl.GetString() ?? string.Empty : string.Empty);
            rgFirstReleaseDate = rg.TryGetProperty("first-release-date", out var frdEl)
                ? frdEl.GetString() ?? string.Empty
                : string.Empty;

            if (rg.TryGetProperty("secondary-types", out var stEl))
            {
                secondaryTypes =
                [
                    ..stEl.EnumerateArray()
                        .Select(e => ReleaseGroupTypeParser.ParseSecondaryType(e.GetString() ?? string.Empty))
                        .Where(t => t != ReleaseGroupSecondaryType.Unknown)
                ];
            }
        }

        var trackNumber = 0;
        var discNumber = 1;
        var totalTracks = 0;

        if (release.TryGetProperty("media", out var media))
        {
            foreach (var medium in media.EnumerateArray())
            {
                if (!medium.TryGetProperty("tracks", out var tracks))
                {
                    continue;
                }

                using var enumerator = tracks.EnumerateArray().GetEnumerator();
                if (!enumerator.MoveNext())
                {
                    continue;
                }

                if (medium.TryGetProperty("position", out var posEl))
                {
                    discNumber = posEl.GetInt32();
                }

                if (medium.TryGetProperty("track-count", out var countEl))
                {
                    totalTracks = countEl.GetInt32();
                }

                var trackEl = enumerator.Current;
                if (trackEl.TryGetProperty("number", out var numEl) &&
                    int.TryParse(numEl.GetString(), out var n))
                {
                    trackNumber = n;
                }

                break;
            }
        }

        var artistName = release.TryGetProperty("artist-credit", out var credits)
            ? BuildArtistCredit(credits)
            : fallbackArtist;

        return new ReleaseCandidate(
            mbReleaseId, releaseName, artistName,
            trackNumber, discNumber, totalTracks, releaseDate,
            status, country,
            mbReleaseGroupId, primaryType, secondaryTypes, rgFirstReleaseDate);
    }

    private static string EscapeLucene(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}

/// <summary>
/// First release date and genres for a MusicBrainz release group.
/// </summary>
public record MbReleaseGroupInfo(
    string ReleaseGroupId,
    string FirstReleaseDate,
    IReadOnlyList<string> Genres);
