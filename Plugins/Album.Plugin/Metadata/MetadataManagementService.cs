// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Album.Plugin.Data.Models;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

/// <summary>
/// Coordinator for all metadata identification work.
/// Ties together fingerprinting (fpcalc), AcoustID lookup, and MusicBrainz queries.
/// Maintains a per-scan session cache — call <see cref="ClearSessionCache"/> before each scan.
/// </summary>
public class MetadataManagementService(
    FpcalcService fpcalcService,
    AcoustIdClient acoustIdClient,
    MusicBrainzClient musicBrainzClient,
    ILogger<MetadataManagementService> logger)
{
    private const double MinCandidateScore = 0.4;
    private const int MaxCandidates = 3;

    private readonly ConcurrentDictionary<string, MusicBrainzRecording?> _recordingCache = new();
    private readonly ConcurrentDictionary<string, MbReleaseGroupInfo> _releaseGroupCache = new();

    /// <summary>Whether fpcalc was found on this system.</summary>
    public bool IsFpcalcAvailable => fpcalcService.IsAvailable;

    // -------------------------------------------------------------------------
    // Session cache
    // -------------------------------------------------------------------------

    /// <summary>
    /// Clears the recording and release-group caches. Call once before starting a scan.
    /// </summary>
    public void ClearSessionCache()
    {
        _recordingCache.Clear();
        _releaseGroupCache.Clear();
    }

    /// <summary>
    /// Returns cached genres for a release group, or an empty list if not yet fetched.
    /// </summary>
    public IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId) =>
        _releaseGroupCache.TryGetValue(releaseGroupId, out var info) ? info.Genres : [];

    // -------------------------------------------------------------------------
    // Release-group date and genres
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the first commercial release date for a release group.
    /// Tries the release-group endpoint first; falls back to looking up the specific
    /// release which embeds its release-group. Caches the result.
    /// </summary>
    public async Task<string> GetFirstReleaseDateAsync(
        string releaseGroupId, string releaseId, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(releaseGroupId))
        {
            var info = await GetReleaseGroupInfoAsync(releaseGroupId, ct);
            if (info?.FirstReleaseDate is { Length: >= 4 })
            {
                return info.FirstReleaseDate;
            }
        }

        if (string.IsNullOrEmpty(releaseId))
        {
            return string.Empty;
        }

        // Fallback: get the release-group ID via the release, then fetch full info.
        var stub = await musicBrainzClient.GetReleaseGroupViaReleaseAsync(releaseId, ct);
        if (stub is null)
        {
            return string.Empty;
        }

        if (!string.IsNullOrEmpty(stub.FirstReleaseDate))
        {
            _releaseGroupCache.TryAdd(stub.ReleaseGroupId, stub);
            return stub.FirstReleaseDate;
        }

        // The release endpoint doesn't include genres — fetch the full release-group now.
        var full = await GetReleaseGroupInfoAsync(stub.ReleaseGroupId, ct);
        return full?.FirstReleaseDate ?? string.Empty;
    }

    // -------------------------------------------------------------------------
    // Identification — fingerprint pipeline
    // -------------------------------------------------------------------------

    /// <summary>
    /// Full fingerprint identification pipeline for a single file:
    /// fpcalc → AcoustID → MusicBrainz recording lookup → optional recording search to
    /// supplement release candidates.
    /// Returns null if fpcalc is unavailable, the fingerprint fails, or no match is found.
    /// </summary>
    public async Task<IdentificationResult> IdentifyByFingerprintAsync(
        string filePath, TrackTags tags, string acoustIdApiKey, CancellationToken ct = default)
    {
        var fpResult = await fpcalcService.GetFingerprintAsync(filePath, ct);
        if (fpResult is null)
        {
            return fpcalcService.IsAvailable
                ? new IdentificationResult(null, IdentificationStatus.FingerprintFailed)
                : new IdentificationResult(null, IdentificationStatus.FpcalcUnavailable);
        }

        var candidates = await acoustIdClient.LookupAsync(acoustIdApiKey, fpResult.Fingerprint, fpResult.Duration, ct);
        if (candidates.Count == 0)
        {
            return new IdentificationResult(null, IdentificationStatus.NoMatch);
        }

        var recordings = new List<MusicBrainzRecording>();

        foreach (var candidate in candidates)
        {
            if (candidate.Score < MinCandidateScore || recordings.Count >= MaxCandidates)
            {
                break;
            }

            var recording = await GetRecordingAsync(candidate.MbRecordingId, candidate.Score, ct);
            if (recording is null)
            {
                continue;
            }

            recordings.Add(recording);

            // Stop early once we have a high-confidence match that matches the existing tags.
            var best = recordings.OrderByDescending(r => CombinedScore(r, tags)).First();
            if (AdjustedConfidence(best, tags) >= tags.MinimumConfidence)
            {
                break;
            }
        }

        if (recordings.Count == 0)
        {
            return new IdentificationResult(null, IdentificationStatus.NoMatch);
        }

        var primary = recordings.OrderByDescending(r => CombinedScore(r, tags)).First();

        // Merge release candidates from all recordings that share the same track title,
        // so the user sees all editions of the same song.
        var mergedCandidates = recordings
            .Where(r => TokenOverlap(r.Title, primary.Title) >= 0.5)
            .SelectMany(r => r.ReleaseCandidates)
            .GroupBy(rc => rc.MbReleaseId)
            .Select(g => g.First())
            .ToList();

        var result = primary with
        {
            Confidence = AdjustedConfidence(primary, tags),
            ReleaseCandidates = mergedCandidates.Count > primary.ReleaseCandidates.Count
                ? mergedCandidates
                : primary.ReleaseCandidates
        };

        // Supplement with a recording search to catch releases not linked in AcoustID.
        result = await SupplementReleaseCandidatesAsync(result, ct);

        return new IdentificationResult(result, IdentificationStatus.Matched);
    }

    // -------------------------------------------------------------------------
    // Identification — tag-based lookup
    // -------------------------------------------------------------------------

    /// <summary>
    /// Looks up release candidates using existing tag data (title + artist) when no
    /// fingerprint is available or needed. Returns null if no candidates are found.
    /// </summary>
    public async Task<MusicBrainzRecording?> IdentifyByTagsAsync(TrackTags tags, CancellationToken ct = default)
    {
        var releases = await musicBrainzClient.SearchRecordingsAsync(tags.Title, tags.Artist, ct);
        if (releases.Count == 0)
        {
            return null;
        }

        return new MusicBrainzRecording(
            string.Empty,
            tags.Title,
            tags.Artist,
            string.Empty,
            tags.Year,
            (int)tags.TrackNumber,
            1.0,
            releases,
            []);
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    private async Task<MbReleaseGroupInfo?> GetReleaseGroupInfoAsync(
        string releaseGroupId, CancellationToken ct)
    {
        if (_releaseGroupCache.TryGetValue(releaseGroupId, out var cached))
        {
            return cached;
        }

        var info = await musicBrainzClient.GetReleaseGroupAsync(releaseGroupId, ct);
        if (info is not null)
        {
            _releaseGroupCache[releaseGroupId] = info;
        }

        return info;
    }

    private async Task<MusicBrainzRecording?> GetRecordingAsync(
        string mbRecordingId, double score, CancellationToken ct)
    {
        if (_recordingCache.TryGetValue(mbRecordingId, out var cached))
        {
            return cached is null ? null : cached with { Confidence = score };
        }

        var recording = await musicBrainzClient.GetRecordingAsync(mbRecordingId, score, ct);
        _recordingCache[mbRecordingId] = recording;
        return recording;
    }

    private async Task<MusicBrainzRecording> SupplementReleaseCandidatesAsync(
        MusicBrainzRecording recording, CancellationToken ct)
    {
        logger.LogDebug("Supplementing release candidates for '{Title}' via recording search", recording.Title);
        var extra = await musicBrainzClient.SearchRecordingsAsync(recording.Title, recording.Artist, ct);
        if (extra.Count == 0)
        {
            return recording;
        }

        var existingIds = recording.ReleaseCandidates.Select(r => r.MbReleaseId).ToHashSet();
        var newCandidates = extra.Where(r => !existingIds.Contains(r.MbReleaseId)).ToList();

        return newCandidates.Count > 0
            ? recording with { ReleaseCandidates = [..recording.ReleaseCandidates, ..newCandidates] }
            : recording;
    }

    // -------------------------------------------------------------------------
    // Confidence scoring
    // -------------------------------------------------------------------------

    // Blends the AcoustID score with title/artist token similarity against the
    // file's existing tags. When tags are missing the raw AcoustID score is used.
    private static double CombinedScore(MusicBrainzRecording recording, TrackTags tags)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(tags.Title);
        var hasArtist = !string.IsNullOrWhiteSpace(tags.Artist);

        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(tags.Title, recording.Title) : 0.5;
        var artistSim = hasArtist ? TokenOverlap(tags.Artist, recording.Artist) : 0.5;
        return recording.Confidence * 0.6 + (titleSim + artistSim) / 2.0 * 0.4;
    }

    // Scales confidence down when title/artist don't match the recording —
    // a high AcoustID score doesn't help if the tags are clearly wrong.
    private static double AdjustedConfidence(MusicBrainzRecording recording, TrackTags tags)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(tags.Title);
        var hasArtist = !string.IsNullOrWhiteSpace(tags.Artist);

        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(tags.Title, recording.Title) : 1.0;
        var artistSim = hasArtist ? TokenOverlap(tags.Artist, recording.Artist) : 1.0;
        return recording.Confidence * (0.5 + (titleSim + artistSim) / 2.0 * 0.5);
    }

    private static double TokenOverlap(string a, string b)
    {
        var sep = new[] { ' ', '-', '_', '.', ',', '\'', '(', ')' };
        var aWords = a.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bWords = b.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries);

        if (aWords.Count == 0)
        {
            return 0;
        }

        return (double)bWords.Count(w => aWords.Contains(w)) / Math.Max(aWords.Count, bWords.Length);
    }
}

/// <summary>
/// Tag data read from the audio file, passed into identification methods.
/// </summary>
public record TrackTags(
    string Title,
    string Artist,
    string Album,
    uint Year,
    uint TrackNumber,
    uint DiscNumber,
    string MbRecordingId,
    IReadOnlyList<string> Genres,
    double MinimumConfidence = 0.8)
{
    public static readonly TrackTags Empty =
        new(string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty, []);
}

/// <summary>
/// The outcome of an identification attempt.
/// </summary>
public record IdentificationResult(MusicBrainzRecording? Recording, IdentificationStatus Status);

public enum IdentificationStatus
{
    Matched,
    NoMatch,
    FingerprintFailed,
    FpcalcUnavailable
}
