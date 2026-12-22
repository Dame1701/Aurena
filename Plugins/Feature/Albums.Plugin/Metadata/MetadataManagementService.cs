// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Metadata;

internal interface IMetadataManagementService
{
    void ClearSessionCache();
    IReadOnlyList<string> GetCachedReleaseGroupGenres(string releaseGroupId);
    Task<string> GetFirstReleaseDateAsync(string releaseGroupId, string releaseId, CancellationToken ct = default);

    // The recording whose AcoustID fingerprint matches the file, scored against what its tags say.
    // minimumConfidence is the bar at which the search stops looking for a better candidate.
    Task<IdentificationResult> IdentifyByFingerprintAsync(string filePath, EmbeddedTags tags, string acoustIdApiKey,
        double minimumConfidence, CancellationToken ct = default);

    // The releases MusicBrainz lists for a recording with this title and artist; empty when there are none.
    // A guess from the tags alone: it names no recording and carries no confidence.
    Task<IReadOnlyList<ReleaseCandidate>> SearchReleasesByTagsAsync(EmbeddedTags tags, CancellationToken ct = default);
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
    private readonly ConcurrentDictionary<string, ReleaseGroupInfo> _releaseGroupCache = new();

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
        string filePath, EmbeddedTags tags, string acoustIdApiKey, double minimumConfidence,
        CancellationToken ct = default)
    {
        FpcalcResult? fpResult;
        try
        {
            fpResult = await fpcalcService.GetFingerprintAsync(filePath, ct);
        }
        catch (FpcalcNotInstalledException)
        {
            return new IdentificationResult(null, IdentificationStatus.FpcalcUnavailable);
        }

        if (fpResult is null)
        {
            return new IdentificationResult(null, IdentificationStatus.FingerprintFailed);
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
            var best = recordings.OrderByDescending(r => MatchScorer.CombinedScore(r, tags)).First();
            if (MatchScorer.AdjustedConfidence(best, tags) >= minimumConfidence)
            {
                break;
            }
        }

        if (recordings.Count == 0)
        {
            return new IdentificationResult(null, IdentificationStatus.NoMatch);
        }

        var primary = recordings.OrderByDescending(r => MatchScorer.CombinedScore(r, tags)).First();
        var mergedCandidates = recordings
            .Where(r => MatchScorer.TokenOverlap(r.Title, primary.Title) >= 0.5)
            .SelectMany(r => r.ReleaseCandidates)
            .GroupBy(rc => rc.MbReleaseId)
            .Select(g => g.First())
            .ToList();

        var result = primary with
        {
            Confidence = MatchScorer.AdjustedConfidence(primary, tags),
            ReleaseCandidates = mergedCandidates.Count > primary.ReleaseCandidates.Count
                ? mergedCandidates
                : primary.ReleaseCandidates
        };

        result = await SupplementReleaseCandidatesAsync(result, ct);
        return new IdentificationResult(result, IdentificationStatus.Matched);
    }

    public Task<IReadOnlyList<ReleaseCandidate>> SearchReleasesByTagsAsync(
        EmbeddedTags tags, CancellationToken ct = default)
        => musicBrainzClient.SearchRecordingsAsync(tags.Title, tags.Artist, ct);

    private async Task<ReleaseGroupInfo?> GetReleaseGroupInfoAsync(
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

        try
        {
            var recording = await musicBrainzClient.GetRecordingAsync(mbRecordingId, score, ct);
            _recordingCache[mbRecordingId] = recording;
            return recording;
        }
        catch (MusicBrainzUnavailableException ex)
        {
            // Only a definitive answer (found, or MusicBrainz has no such recording) is cached: a transient
            // failure must stay retryable rather than becoming "no match" for the rest of the session.
            logger.LogWarning(ex, "Skipping recording '{Id}': MusicBrainz is unavailable", mbRecordingId);
            return null;
        }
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
}
