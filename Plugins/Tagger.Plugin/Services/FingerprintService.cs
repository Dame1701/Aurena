// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Tagger.Plugin.Settings;
using File = TagLib.File;

namespace Tagger.Plugin.Services;

public class FingerprintService(
    IHttpClientFactory httpClientFactory,
    TaggerSettings settings,
    ILogger<FingerprintService> logger)
{
    // MusicBrainz allows 1 request/second per IP. Serialise all calls through
    // a single gate and enforce the minimum interval between them.
    private readonly SemaphoreSlim _mbGate = new(1, 1);
    private DateTime _lastMbRequest = DateTime.MinValue;
    private static readonly TimeSpan MbMinInterval = TimeSpan.FromMilliseconds(1100);

    public async Task<(string Fingerprint, double Duration)?> GetFingerprintAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        try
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

            if (string.IsNullOrEmpty(fingerprint))
                return null;

            return (fingerprint, duration);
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
        if (string.IsNullOrEmpty(settings.AcoustIdApiKey))
        {
            logger.LogWarning("AcoustID API key is not configured");
            return [];
        }

        try
        {
            var client = httpClientFactory.CreateClient("AcoustID");
            var url =
                $"https://api.acoustid.org/v2/lookup?client={Uri.EscapeDataString(settings.AcoustIdApiKey)}" +
                $"&meta=recordings&duration={duration:F0}&fingerprint={Uri.EscapeDataString(fingerprint)}";

            using var response = await client.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = doc.RootElement;

            if (root.GetProperty("status").GetString() != "ok")
                return [];

            var results = new List<(string MbRecordingId, double Score)>();

            foreach (var result in root.GetProperty("results").EnumerateArray())
            {
                var score = result.GetProperty("score").GetDouble();
                if (!result.TryGetProperty("recordings", out var recordings))
                    continue;

                foreach (var rec in recordings.EnumerateArray())
                {
                    var mbId = rec.GetProperty("id").GetString();
                    if (!string.IsNullOrEmpty(mbId))
                        results.Add((mbId, score));
                }
            }

            return results
                .OrderByDescending(r => r.Score)
                .ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AcoustID lookup failed");
            return [];
        }
    }

    public async Task<MusicBrainzRecording?> LookupMusicBrainzAsync(
        string mbRecordingId, double confidence, CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"https://musicbrainz.org/ws/2/recording/{mbRecordingId}" +
                      "?inc=artist-credits+releases+media&fmt=json";

            using var response = await RateLimitedMusicBrainzGetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = doc.RootElement;

            var title = root.GetProperty("title").GetString() ?? string.Empty;

            var artist = root.TryGetProperty("artist-credit", out var credits)
                ? BuildArtistCredit(credits)
                : string.Empty;

            var (album, year, trackNumber) = ExtractReleaseInfo(root);

            return new MusicBrainzRecording(mbRecordingId, title, artist, album, year, trackNumber, confidence);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MusicBrainz lookup failed for recording '{Id}'", mbRecordingId);
            return null;
        }
    }

    public async Task<bool> WriteTagsAsync(string filePath, MusicBrainzRecording recording)
    {
        try
        {
            await Task.Run(() =>
            {
                using var file = File.Create(filePath);
                if (file is null)
                    return;

                if (settings.OverwriteTitle && !string.IsNullOrEmpty(recording.Title))
                    file.Tag.Title = recording.Title;

                if (settings.OverwriteArtist && !string.IsNullOrEmpty(recording.Artist))
                    file.Tag.AlbumArtists = [recording.Artist];

                if (settings.OverwriteAlbum && !string.IsNullOrEmpty(recording.Album))
                    file.Tag.Album = recording.Album;

                if (settings.OverwriteYear && recording.Year > 0)
                    file.Tag.Year = recording.Year;

                if (settings.OverwriteTrackNumber && recording.TrackNumber > 0)
                    file.Tag.Track = (uint)recording.TrackNumber;

                file.Save();
            });
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to write tags to '{File}'", filePath);
            return false;
        }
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
                await Task.Delay(wait, cancellationToken);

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
                    parts.Add(name);
            }

            if (credit.TryGetProperty("joinphrase", out var join))
            {
                var phrase = join.GetString();
                if (!string.IsNullOrEmpty(phrase))
                    parts.Add(phrase);
            }
        }

        return string.Concat(parts);
    }

    private static (string Album, uint Year, int TrackNumber) ExtractReleaseInfo(JsonElement root)
    {
        if (!root.TryGetProperty("releases", out var releases))
            return (string.Empty, 0, 0);

        foreach (var release in releases.EnumerateArray())
        {
            var album = release.GetProperty("title").GetString() ?? string.Empty;

            uint year = 0;
            if (release.TryGetProperty("date", out var dateEl))
            {
                var date = dateEl.GetString() ?? string.Empty;
                if (date.Length >= 4 && uint.TryParse(date[..4], out var y))
                    year = y;
            }

            var trackNumber = 0;
            if (release.TryGetProperty("media", out var media))
            {
                foreach (var medium in media.EnumerateArray())
                {
                    if (!medium.TryGetProperty("tracks", out var tracks))
                        continue;

                    foreach (var track in tracks.EnumerateArray())
                    {
                        if (track.TryGetProperty("number", out var numEl))
                        {
                            var numStr = numEl.GetString() ?? string.Empty;
                            if (int.TryParse(numStr, out var n))
                                trackNumber = n;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(album))
                return (album, year, trackNumber);
        }

        return (string.Empty, 0, 0);
    }
}
