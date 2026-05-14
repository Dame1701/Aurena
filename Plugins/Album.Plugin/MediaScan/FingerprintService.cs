// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Album.Plugin.Data.Models;
using Album.Plugin.Integrations.MusicBrainz;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.MediaScan;

public class FingerprintService(
    IHttpClientFactory httpClientFactory,
    MediaScanSettings settings,
    ILogger<FingerprintService> logger)
{
    private static readonly TimeSpan MbMinInterval = TimeSpan.FromMilliseconds(1100);

    private static readonly int MbResultLimit = 200;

    // MusicBrainz allows 1 request/second per IP. Serialise all calls through
    // a single gate and enforce the minimum interval between them.
    private readonly SemaphoreSlim _mbGate = new(1, 1);

    // Per-scan recording cache — avoids re-fetching the same MB recording ID when multiple
    // files share a candidate (common in albums). Call ClearSessionCache() before each scan.
    private readonly ConcurrentDictionary<string, MusicBrainzRecording?> _mbRecordingCache = new();
    private readonly ConcurrentDictionary<string, string> _releaseGroupDateCache = new();
    private DateTime _lastMbRequest = DateTime.MinValue;

    public async Task<(string Fingerprint, double Duration)?> GetFingerprintAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = "fpcalc",
            ArgumentList = { "-json", "-length", "120", filePath },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        process.Start();

        try
        {
            var json = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(cancellationToken);
                logger.LogWarning("fpcalc exited with code {Code} for '{File}': {Error}",
                    process.ExitCode, filePath, error);
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var fingerprint = root.GetProperty("fingerprint").GetString();
            var duration = root.GetProperty("duration").GetDouble();

            return string.IsNullOrEmpty(fingerprint) ? null : (fingerprint, duration);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill();
            }
            catch
            {
                /* best effort */
            }

            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to fingerprint '{File}'", filePath);
            return null;
        }
    }

    public async Task<IReadOnlyList<(string MbRecordingId, double Score)>> LookupAcoustIdAsync(
        string fingerprint, double duration, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.AcoustIdApiKey))
        {
            logger.LogWarning("AcoustID API key is not configured");
            return [];
        }

        try
        {
            var client = httpClientFactory.CreateClient("AcoustID");
            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client"] = settings.AcoustIdApiKey.Trim(),
                ["meta"] = "recordings",
                ["duration"] = ((int)duration).ToString(),
                ["fingerprint"] = fingerprint
            });

            using var response =
                await client.PostAsync("https://api.acoustid.org/v2/lookup", content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("AcoustID returned {Status}: {Body}", (int)response.StatusCode, body);
                return [];
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (root.GetProperty("status").GetString() != "ok")
            {
                return [];
            }

            var results = new List<(string MbRecordingId, double Score)>();

            foreach (var result in root.GetProperty("results").EnumerateArray())
            {
                var score = result.GetProperty("score").GetDouble();
                if (!result.TryGetProperty("recordings", out var recordings))
                {
                    continue;
                }

                foreach (var rec in recordings.EnumerateArray())
                {
                    var mbId = rec.GetProperty("id").GetString();
                    if (!string.IsNullOrEmpty(mbId))
                    {
                        results.Add((mbId, score));
                    }
                }
            }

            return results
                .OrderByDescending(r => r.Score)
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AcoustID lookup failed");
            return [];
        }
    }

    public void ClearSessionCache()
    {
        _mbRecordingCache.Clear();
        _releaseGroupDateCache.Clear();
    }

    // Returns the original commercial release date for the album concept.
    // Tries the release-group endpoint first (uses cache); if the release-group ID
    // is absent or that call fails, falls back to querying the specific release which
    // embeds its release-group with first-release-date.
    public async Task<string> GetFirstReleaseDateAsync(
        string releaseGroupId, string releaseId, CancellationToken cancellationToken = default)
    {
        // Fast path: release-group ID already known.
        if (!string.IsNullOrEmpty(releaseGroupId))
        {
            var fromGroup = await GetReleaseGroupFirstReleaseDateAsync(releaseGroupId, cancellationToken);
            if (fromGroup.Length >= 4)
            {
                return fromGroup;
            }
        }

        // Fallback: look up the specific release — it embeds its release-group.
        if (string.IsNullOrEmpty(releaseId))
        {
            return string.Empty;
        }

        try
        {
            var url = $"https://musicbrainz.org/ws/2/release/{releaseId}?inc=release-groups&fmt=json";
            using var response = await RateLimitedMusicBrainzGetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return string.Empty;
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!doc.RootElement.TryGetProperty("release-group", out var rg))
            {
                return string.Empty;
            }

            var rgId = rg.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
            var date = rg.TryGetProperty("first-release-date", out var dateEl)
                ? dateEl.GetString() ?? string.Empty
                : string.Empty;

            if (!string.IsNullOrEmpty(rgId))
            {
                _releaseGroupDateCache[rgId] = date;
            }

            return date;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Release lookup failed for '{Id}'", releaseId);
            return string.Empty;
        }
    }

    private async Task<string> GetReleaseGroupFirstReleaseDateAsync(
        string releaseGroupId, CancellationToken cancellationToken)
    {
        if (_releaseGroupDateCache.TryGetValue(releaseGroupId, out var cached))
        {
            return cached;
        }

        try
        {
            var url = $"https://musicbrainz.org/ws/2/release-group/{releaseGroupId}?fmt=json";
            using var response = await RateLimitedMusicBrainzGetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return string.Empty;
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var date = doc.RootElement.TryGetProperty("first-release-date", out var el)
                ? el.GetString() ?? string.Empty
                : string.Empty;

            _releaseGroupDateCache[releaseGroupId] = date;
            return date;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Release group lookup failed for '{Id}'", releaseGroupId);
            return string.Empty;
        }
    }

    public async Task<MusicBrainzRecording?> LookupMusicBrainzAsync(
        string mbRecordingId, double confidence, CancellationToken cancellationToken = default)
    {
        // Return cached result (confidence may differ from the cached entry's value, but
        // the recording data is the same — the caller applies its own confidence anyway).
        if (_mbRecordingCache.TryGetValue(mbRecordingId, out var hit))
        {
            return hit is null ? null : hit with { Confidence = confidence };
        }

        try
        {
            var url = $"https://musicbrainz.org/ws/2/recording/{mbRecordingId}" +
                      "?inc=artist-credits+releases+release-groups+media&fmt=json&limit={MbResultLimit}";

            using var response = await RateLimitedMusicBrainzGetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = doc.RootElement;

            var title = root.GetProperty("title").GetString() ?? string.Empty;

            var artist = root.TryGetProperty("artist-credit", out var credits)
                ? BuildArtistCredit(credits)
                : string.Empty;

            var (album, year, trackNumber, releaseCandidates) = ExtractReleaseInfo(root, artist);

            var result = new MusicBrainzRecording(mbRecordingId, title, artist, album, year, trackNumber, confidence,
                releaseCandidates);
            _mbRecordingCache[mbRecordingId] = result;
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz lookup failed for recording '{Id}'", mbRecordingId);
            _mbRecordingCache[mbRecordingId] = null;
            return null;
        }
    }

    public async Task<IReadOnlyList<MusicBrainzReleaseTrack>> LookupReleaseTracksAsync(
        string mbReleaseId, CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"https://musicbrainz.org/ws/2/release/{mbReleaseId}?inc=recordings&fmt=json";
            using var response = await RateLimitedMusicBrainzGetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = doc.RootElement;

            var result = new List<MusicBrainzReleaseTrack>();
            if (!root.TryGetProperty("media", out var media))
            {
                return result;
            }

            foreach (var medium in media.EnumerateArray())
            {
                var disc = medium.TryGetProperty("position", out var posEl) ? posEl.GetInt32() : 1;
                if (!medium.TryGetProperty("tracks", out var tracks))
                {
                    continue;
                }

                foreach (var track in tracks.EnumerateArray())
                {
                    var position = track.TryGetProperty("position", out var tPosEl) ? tPosEl.GetInt32() : 0;
                    var title = track.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? "" : "";
                    var recordingId = "";
                    if (track.TryGetProperty("recording", out var rec))
                    {
                        recordingId = rec.TryGetProperty("id", out var recIdEl) ? recIdEl.GetString() ?? "" : "";
                    }

                    result.Add(new MusicBrainzReleaseTrack(position, disc, title, recordingId));
                }
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz release lookup failed for '{Id}'", mbReleaseId);
            return [];
        }
    }

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchRecordingReleasesAsync(
        string title, string artist, CancellationToken ct)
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
        var url = $"https://musicbrainz.org/ws/2/recording?query={query}&limit={MbResultLimit}&fmt=json";

        try
        {
            using var response = await RateLimitedMusicBrainzGetAsync(url, ct);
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

                foreach (var release in recReleases.EnumerateArray())
                {
                    var releaseId = release.TryGetProperty("id", out var idEl)
                        ? idEl.GetString() ?? string.Empty
                        : string.Empty;
                    if (string.IsNullOrEmpty(releaseId) || !seen.Add(releaseId))
                    {
                        continue;
                    }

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
                            rg.TryGetProperty("primary-type", out var ptEl)
                                ? ptEl.GetString() ?? string.Empty
                                : string.Empty);
                        rgFirstReleaseDate = rg.TryGetProperty("first-release-date", out var frdEl)
                            ? frdEl.GetString() ?? string.Empty
                            : string.Empty;
                        if (rg.TryGetProperty("secondary-types", out var stEl))
                        {
                            secondaryTypes =
                            [
                                ..stEl.EnumerateArray()
                                    .Select(e =>
                                        ReleaseGroupTypeParser.ParseSecondaryType(e.GetString() ?? string.Empty))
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
                        : artist;

                    releases.Add(new ReleaseCandidate(
                        releaseId, releaseName, artistName,
                        trackNumber, discNumber, totalTracks, releaseDate,
                        status, country,
                        mbReleaseGroupId, primaryType, secondaryTypes, rgFirstReleaseDate));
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
            logger.LogError(ex, "MusicBrainz recording search failed for '{Title}' / '{Artist}'", title, artist);
            return [];
        }
    }

    private static string EscapeLucene(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    // Holds the gate for the full duration of the HTTP call so no second request
    // can start until the first one completes and the minimum interval has passed.
    private async Task<HttpResponseMessage> RateLimitedMusicBrainzGetAsync(
        string url, CancellationToken cancellationToken)
    {
        await _mbGate.WaitAsync(cancellationToken);
        try
        {
            var elapsed = DateTime.UtcNow - _lastMbRequest;
            var wait = MbMinInterval - elapsed;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }

            var client = httpClientFactory.CreateClient("MusicBrainz");
            var response = await client.GetAsync(url, cancellationToken);
            _lastMbRequest = DateTime.UtcNow;
            return response;
        }
        finally
        {
            _mbGate.Release();
        }
    }

    private static string BuildArtistCredit(JsonElement credits)
    {
        var parts = new List<string>();
        foreach (var credit in credits.EnumerateArray())
        {
            if (credit.TryGetProperty("artist", out var artist))
            {
                var name = artist.GetProperty("name").GetString();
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

    private static (string Album, uint Year, int TrackNumber, IReadOnlyList<ReleaseCandidate> Candidates)
        ExtractReleaseInfo(
            JsonElement root, string artist)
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
            var mbReleaseId = release.TryGetProperty("id", out var idEl)
                ? idEl.GetString() ?? string.Empty
                : string.Empty;
            var releaseName = release.GetProperty("title").GetString() ?? string.Empty;
            var status = release.TryGetProperty("status", out var statusEl)
                ? statusEl.GetString() ?? string.Empty
                : string.Empty;
            var country = release.TryGetProperty("country", out var countryEl)
                ? countryEl.GetString() ?? string.Empty
                : string.Empty;

            var releaseDate = string.Empty;
            uint year = 0;
            if (release.TryGetProperty("date", out var dateEl))
            {
                releaseDate = dateEl.GetString() ?? string.Empty;
                if (releaseDate.Length >= 4 && uint.TryParse(releaseDate[..4], out var y))
                {
                    year = y;
                }
            }

            var mbReleaseGroupId = string.Empty;
            var releaseGroupPrimaryType = ReleaseGroupPrimaryType.Unknown;
            List<ReleaseGroupSecondaryType> releaseGroupSecondaryTypes = [];
            var releaseGroupFirstReleaseDate = string.Empty;
            if (release.TryGetProperty("release-group", out var rg))
            {
                mbReleaseGroupId = rg.TryGetProperty("id", out var rgIdEl)
                    ? rgIdEl.GetString() ?? string.Empty
                    : string.Empty;
                releaseGroupPrimaryType = ReleaseGroupTypeParser.ParsePrimaryType(
                    rg.TryGetProperty("primary-type", out var ptEl) ? ptEl.GetString() ?? string.Empty : string.Empty);
                releaseGroupFirstReleaseDate = rg.TryGetProperty("first-release-date", out var frdEl)
                    ? frdEl.GetString() ?? string.Empty
                    : string.Empty;
                if (rg.TryGetProperty("secondary-types", out var stEl))
                {
                    releaseGroupSecondaryTypes =
                    [
                        ..stEl.EnumerateArray()
                            .Select(e => ReleaseGroupTypeParser.ParseSecondaryType(e.GetString() ?? string.Empty))
                            .Where(t => t != ReleaseGroupSecondaryType.Unknown)
                    ];
                }
            }

            // tracks[] in the recording endpoint only contains the recording being queried.
            // Find the medium where it appears to get the correct disc number and track count.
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

                    // This medium contains the recording — read disc info and break
                    if (medium.TryGetProperty("position", out var posEl))
                    {
                        discNumber = posEl.GetInt32();
                    }

                    if (medium.TryGetProperty("track-count", out var countEl))
                    {
                        totalTracks = countEl.GetInt32();
                    }

                    var trackEl = enumerator.Current;
                    if (trackEl.TryGetProperty("number", out var numEl))
                    {
                        var numStr = numEl.GetString() ?? string.Empty;
                        if (int.TryParse(numStr, out var n))
                        {
                            trackNumber = n;
                        }
                    }

                    break;
                }
            }

            candidates.Add(new ReleaseCandidate(
                mbReleaseId, releaseName, artist,
                trackNumber, discNumber, totalTracks, releaseDate,
                status, country,
                mbReleaseGroupId, releaseGroupPrimaryType, releaseGroupSecondaryTypes, releaseGroupFirstReleaseDate));

            if (string.IsNullOrEmpty(bestAlbum) && !string.IsNullOrEmpty(releaseName))
            {
                bestAlbum = releaseName;
                bestYear = year;
                bestTrackNumber = trackNumber;
            }
        }

        return (bestAlbum, bestYear, bestTrackNumber, candidates);
    }
}