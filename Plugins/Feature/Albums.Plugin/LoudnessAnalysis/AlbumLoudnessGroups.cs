// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumTrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.LoudnessAnalysis;

// Turns an album into the analyse-loudness node's group — every track resolved to an absolute file, keyed by
// the album source. One album = one group so the node combines its album gain across the whole album. Shared
// by the per-album action and the library sweep; pure so both enumerations are unit-tested without a repo.
internal static class AlbumLoudnessGroups
{
    // Builds the group for an album, or null when there is nothing to analyse. The resume unit is the whole
    // album: album gain is a function of every track, so an album that still has any un-deep-analysed track is
    // measured in full (all its tracks), while an album already entirely deep-analysed (or failed) is skipped.
    // The needsDeepAnalysis predicate carries that per-track decision (from the loudness store); passing one
    // that is always true reproduces a forced re-scan.
    public static LoudnessAnalysisGroup? ForAlbum(
        AlbumEntity album, string? poolRoot, Func<TrackId, bool> needsDeepAnalysis)
    {
        if (album.Tracks.Count == 0 || !album.Tracks.Any(t => needsDeepAnalysis(t.Id)))
        {
            return null;
        }

        // In the album's own canonical order (disc, then index) — the sequence the track list draws, and the
        // measurer works through a group in the order it is given. Each committed measurement lights its row's
        // badge, so handing over the repository's row order (no ORDER BY) would fill the badges in at random.
        var tracks = album.OrderedTracks
            .OfType<AlbumTrackEntity>()
            .Select(t => new LoudnessAnalysisTrack(
                t.Id,
                poolRoot is not null ? FileUtilities.ToAbsolutePath(poolRoot, t.FilePath) : t.FilePath,
                t.Duration))
            .ToImmutableArray();

        // Display label so the Scan tab can show this album as an "Analysed" row — same title/artist/path the
        // album scanner uses for its found rows.
        var label = new LoudnessGroupLabel(
            album.MediaPoolId, "Albums", album.Name, album.Artist, album.DirectoryPath);

        return new LoudnessAnalysisGroup(AlbumFacetMapper.Source, tracks, label);
    }
}