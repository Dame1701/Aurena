// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tools.MergeAlbum;

// What the merge dialog is opened with: the editable rows (a header then its tracks, per album), the
// folders the merge reads from, and the album details pre-filled from the source.
internal sealed record MergePlan(
    string SourceDirectory,
    IReadOnlyList<string> AdditionalDirectories,
    string AlbumName,
    string Artist,
    string Year,
    IReadOnlyList<object> Items,
    HashSet<string> SourceExistingFileNames);

// Turns the source album and the albums merged into it into the rows the merge dialog edits: absolute
// file paths, and track number / disc / title taken from each track's sidecar when it has one, else from
// the library row.
internal sealed class MergePlanBuilder(ISidecarService sidecarService)
{
    public async Task<MergePlan?> BuildAsync(
        Models.Album source,
        IReadOnlyList<Models.Album> targets,
        IReadOnlyDictionary<MediaPoolId, string> poolRoots)
    {
        var sourcePoolRoot = PoolRoot(source, poolRoots);
        var firstSourcePath = source.Tracks.FirstOrDefault()?.FilePath;
        if (firstSourcePath is null)
        {
            return null;
        }

        var sourceDirectory = Path.GetDirectoryName(AbsolutePath(firstSourcePath, sourcePoolRoot)) ?? string.Empty;
        var albumSidecar = await sidecarService.ReadAlbumAsync(sourceDirectory);

        var sourceExistingFiles = source.Tracks
            .Select(t => Path.GetFileName(AbsolutePath(t.FilePath, sourcePoolRoot)))
            .Where(f => !string.IsNullOrEmpty(f))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sourceTracks = await ReadTracksAsync(source, sourcePoolRoot, true, firstDisc: null);
        var sourceLabel = !string.IsNullOrEmpty(albumSidecar?.ReleaseName) ? albumSidecar.ReleaseName : source.Name;
        var items = new List<object> { new MergeSectionHeaderViewModel(sourceLabel, sourceTracks) };
        items.AddRange(sourceTracks);

        var additionalDirectories = new List<string>();
        var nextDisc = sourceTracks.Max(t => (uint)t.DiscNumber!.Value) + 1;
        foreach (var target in targets)
        {
            var targetPoolRoot = PoolRoot(target, poolRoots);
            var firstTargetPath = target.Tracks.FirstOrDefault()?.FilePath;
            if (firstTargetPath is null)
            {
                continue;
            }

            additionalDirectories.Add(
                Path.GetDirectoryName(AbsolutePath(firstTargetPath, targetPoolRoot)) ?? string.Empty);

            var targetTracks = await ReadTracksAsync(target, targetPoolRoot, false, nextDisc);
            nextDisc = targetTracks.Max(t => (uint)t.DiscNumber!.Value) + 1;
            items.Add(new MergeSectionHeaderViewModel(target.Name, targetTracks));
            items.AddRange(targetTracks);
        }

        return new MergePlan(
            sourceDirectory,
            additionalDirectories,
            $"{sourceLabel} (merged)",
            !string.IsNullOrEmpty(albumSidecar?.ArtistName) ? albumSidecar.ArtistName : source.Artist,
            !string.IsNullOrEmpty(albumSidecar?.ReleaseDate)
                ? albumSidecar.ReleaseDate
                : source.Year > 0
                    ? source.Year.ToString()
                    : string.Empty,
            items,
            sourceExistingFiles);
    }

    // A track's disc is its sidecar's, else its library row's. firstDisc places the album's own first disc
    // at that number (an album merged in follows the source's discs, keeping its own disc spacing); null
    // keeps the album's discs as they are.
    private async Task<List<MergeTrackViewModel>> ReadTracksAsync(
        Models.Album album, string? poolRoot, bool isFromSource, uint? firstDisc)
    {
        var rows = new List<(MergeTrackViewModel Track, uint Disc)>();
        foreach (var t in album.Tracks.OrderBy(t => t.DiscNumber).ThenBy(t => t.Index))
        {
            var absolutePath = AbsolutePath(t.FilePath, poolRoot);
            var sidecar = await sidecarService.ReadAsync(absolutePath);
            var track = new MergeTrackViewModel(absolutePath, isFromSource)
            {
                TrackNumber = sidecar?.TrackNumber > 0 ? sidecar.TrackNumber : (uint)Math.Max(1, t.Index),
                TrackName = !string.IsNullOrEmpty(sidecar?.Title) ? sidecar.Title : t.Name
            };
            rows.Add((track, sidecar?.DiscNumber > 0 ? sidecar.DiscNumber : (uint)Math.Max(1, t.DiscNumber)));
        }

        var shift = firstDisc is null ? 0 : (long)firstDisc.Value - rows.Min(r => r.Disc);
        foreach (var (track, disc) in rows)
        {
            track.DiscNumber = (uint)(disc + shift);
        }

        return rows.ConvertAll(r => r.Track);
    }

    private static string? PoolRoot(Models.Album album, IReadOnlyDictionary<MediaPoolId, string> poolRoots)
        => poolRoots.TryGetValue(album.MediaPoolId, out var root) ? root : null;

    private static string AbsolutePath(string filePath, string? poolRoot)
        => poolRoot is not null ? FileUtilities.ToAbsolutePath(poolRoot, filePath) : filePath;
}
