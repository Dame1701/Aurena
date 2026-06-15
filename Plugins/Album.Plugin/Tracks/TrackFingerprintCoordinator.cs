// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;

namespace Album.Plugin.Tracks;

// A track that matched a MusicBrainz recording during the scan, plus the edit-state its proposed
// sidecar derives from. Key identifies the track back to its view model (its absolute path).
internal sealed record FingerprintTrackInput(
    string Key,
    MusicBrainzRecording Recording,
    string EditIndex,
    int DiscNumber);

internal sealed record FingerprintTrackOutcome(
    string Key,
    ReleaseCandidate? ChosenRelease,
    string Name,
    TrackSidecar ProposedSidecar);

// The resolved fingerprint result the view model applies. Collection fields and AlbumSidecar are
// null when no release was chosen, in which case the album metadata is left untouched.
internal sealed record FingerprintOutcome(
    string? CollectionName,
    string? CollectionArtist,
    string? CollectionYear,
    AlbumSidecar? AlbumSidecar,
    IReadOnlyList<FingerprintTrackOutcome> Tracks);

internal interface ITrackFingerprintCoordinator
{
    IReadOnlyList<ReleaseCandidate> FindCandidates(IReadOnlyList<MusicBrainzRecording> recordings, int totalTracks);

    string BuildTooltip(FileScanResult result);

    // Derives the persisted match badge/tooltip from a saved sidecar, comparing its stored confidence
    // against the current threshold so a prior MusicBrainz match reappears on every edit-mode entry.
    (TrackFingerprintStatus Status, string Tooltip) DescribePersistedMatch(TrackSidecar? sidecar);

    Task<FingerprintOutcome> ResolveOutcomeAsync(
        ReleaseCandidate? winner, IReadOnlyList<FingerprintTrackInput> tracks, CancellationToken ct);
}

// Owns the post-scan half of fingerprinting: ranking release candidates, then turning the chosen
// release plus the matched recordings into resolved album/track metadata and sidecars. The view
// model drives the scan, the picker dialog and applying this result to its view models.
internal sealed class TrackFingerprintCoordinator(
    ITrackIdentificationService identification,
    IAlbumReleaseMatcher releaseMatcher,
    AcoustIdSettings settings) : ITrackFingerprintCoordinator
{
    public IReadOnlyList<ReleaseCandidate> FindCandidates(
        IReadOnlyList<MusicBrainzRecording> recordings, int totalTracks)
    {
        return releaseMatcher.FindCandidateReleases(recordings, totalTracks);
    }

    public string BuildTooltip(FileScanResult result)
    {
        return result.Status switch
        {
            FileScanStatus.Matched =>
                $"Identified with {result.Recording!.Confidence:P0} confidence",
            FileScanStatus.LowConfidence =>
                $"Matched with low confidence ({result.Recording!.Confidence:P0}, threshold is {settings.MinimumConfidence:P0})",
            FileScanStatus.NoMatch =>
                result.FailureReason ?? "No match found in MusicBrainz",
            FileScanStatus.Failed =>
                result.FailureReason ?? "Fingerprinting failed",
            _ => string.Empty
        };
    }

    public (TrackFingerprintStatus Status, string Tooltip) DescribePersistedMatch(TrackSidecar? sidecar)
    {
        // No recording id, or a legacy sidecar predating the confidence fields, carries no match to show.
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId)
                            || (sidecar.Confidence <= 0 && sidecar.FingerprintedAt.Ticks == 0))
        {
            return (TrackFingerprintStatus.None, string.Empty);
        }

        var matched = sidecar.Confidence >= settings.MinimumConfidence;
        var scanned = sidecar.FingerprintedAt.Ticks != 0
            ? $". Last scan: {sidecar.FingerprintedAt.ToLocalTime():yyyy-MM-dd}"
            : string.Empty;

        var tooltip = matched
            ? $"Identified with {sidecar.Confidence:P0} confidence{scanned}"
            : $"Matched with low confidence ({sidecar.Confidence:P0}, threshold is {settings.MinimumConfidence:P0}){scanned}";

        return (matched ? TrackFingerprintStatus.Matched : TrackFingerprintStatus.LowConfidence, tooltip);
    }

    public async Task<FingerprintOutcome> ResolveOutcomeAsync(
        ReleaseCandidate? winner, IReadOnlyList<FingerprintTrackInput> tracks, CancellationToken ct)
    {
        var recordings = tracks.Select(t => t.Recording).ToList();

        string? collectionName = null;
        string? collectionArtist = null;
        string? collectionYear = null;
        AlbumSidecar? albumSidecar = null;
        IReadOnlyList<string> releaseGroupGenres = [];

        if (winner is not null)
        {
            collectionName = winner.ReleaseName;
            collectionArtist = winner.ArtistName;

            var yearStr = await identification.GetFirstReleaseDateAsync(
                winner.MbReleaseGroupId, winner.MbReleaseId, ct);

            // GetFirstReleaseDateAsync fetches the release-group and caches its genres there.
            releaseGroupGenres = identification.GetCachedReleaseGroupGenres(winner.MbReleaseGroupId);
            yearStr = releaseMatcher.ResolveYear(yearStr, winner, recordings);

            if (yearStr.Length >= 4 && uint.TryParse(yearStr[..4], out var year))
            {
                collectionYear = year.ToString();
            }

            albumSidecar = new AlbumSidecar
            {
                MbReleaseGroupId = winner.MbReleaseGroupId,
                MbReleaseId = winner.MbReleaseId,
                ReleaseName = winner.ReleaseName,
                ArtistName = winner.ArtistName,
                ReleaseDate = winner.ReleaseDate,
                OriginalReleaseDate = yearStr,
                TotalTracks = winner.TotalTracks,
                Genres = [.. releaseGroupGenres]
            };
        }

        var trackOutcomes = new List<FingerprintTrackOutcome>(tracks.Count);
        foreach (var track in tracks)
        {
            var rec = track.Recording;
            var chosen = winner is not null ? releaseMatcher.FindAssignedRelease(rec, winner) : null;

            var sidecar = new TrackSidecar
            {
                MbRecordingId = rec.MbRecordingId,
                Title = rec.Title,
                TrackNumber = uint.TryParse(track.EditIndex, out var tn) ? tn : (uint)rec.TrackNumber,
                DiscNumber = track.DiscNumber > 0 ? (uint)track.DiscNumber : 1u,
                Confidence = rec.Confidence,
                FingerprintedAt = DateTimeOffset.UtcNow,
                Genres = [.. releaseMatcher.ResolveGenres(rec, releaseGroupGenres)]
            };

            trackOutcomes.Add(new FingerprintTrackOutcome(track.Key, chosen, rec.Title, sidecar));
        }

        return new FingerprintOutcome(collectionName, collectionArtist, collectionYear, albumSidecar, trackOutcomes);
    }
}