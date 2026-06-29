// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Metadata;

internal interface IMetadataManagementService
{
    bool IsFpcalcAvailable { get; }
    void ClearSessionCache();
    IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId);
    Task<string> GetFirstReleaseDateAsync(string releaseGroupId, string releaseId, CancellationToken ct = default);

    Task<IdentificationResult> IdentifyByFingerprintAsync(string filePath, TrackTags tags, string acoustIdApiKey,
        CancellationToken ct = default);

    Task<MusicBrainzRecording?> IdentifyByTagsAsync(TrackTags tags, CancellationToken ct = default);
}

internal class MetadataManagementService(
    IFpcalcService fpcalcService,
    IAcoustIdClient acoustIdClient,
    IMusicBrainzClient musicBrainzClient,
    ILogger<MetadataManagementService> logger) : IMetadataManagementService
{
    private const double MinCandidateScore = 0.4;
    private const int MaxCandidates = 3;

    private readonly ConcurrentDictionary<string, MusicBrainzRecording?> _recordingCache = new();
    private readonly ConcurrentDictionary<string, MbReleaseGroupInfoDto> _releaseGroupCache = new();

    public bool IsFpcalcAvailable => fpcalcService.IsAvailable;

    public void ClearSessionCache()
    {
        _recordingCache.Clear();
        _releaseGroupCache.Clear();
    }

    public IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId)
        => _releaseGroupCache.TryGetValue(releaseGroupId, out var info) ? info.Genres : [];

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

        var full = await GetReleaseGroupInfoAsync(stub.ReleaseGroupId, ct);
        return full?.FirstReleaseDate ?? string.Empty;
    }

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

        result = await SupplementReleaseCandidatesAsync(result, ct);
        return new IdentificationResult(result, IdentificationStatus.Matched);
    }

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

    private async Task<MbReleaseGroupInfoDto?> GetReleaseGroupInfoAsync(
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
            return cached is null
                ? null
                : cached with
                {
                    Confidence = score
                };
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
            ? recording with
            {
                ReleaseCandidates = [..recording.ReleaseCandidates, ..newCandidates]
            }
            : recording;
    }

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
        var sep = new[]
        {
            ' ',
            '-',
            '_',
            '.',
            ',',
            '\'',
            '(',
            ')'
        };
        var aWords = a.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bWords = b.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries);

        if (aWords.Count == 0)
        {
            return 0;
        }

        return (double)bWords.Count(aWords.Contains) / Math.Max(aWords.Count, bWords.Length);
    }
}

internal record TrackTags(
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
    public static readonly TrackTags Empty = new(
        string.Empty,
        string.Empty,
        string.Empty,
        0,
        0,
        0,
        string.Empty,
        []);
}

internal record IdentificationResult(MusicBrainzRecording? Recording, IdentificationStatus Status);

internal enum IdentificationStatus
{
    Matched,
    NoMatch,
    FingerprintFailed,
    FpcalcUnavailable
}