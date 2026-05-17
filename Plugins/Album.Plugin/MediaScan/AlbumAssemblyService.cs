// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.RegularExpressions;
using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Metadata;
using Audora.Core.MessageBus;
using Audora.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.MediaScan;

public class AlbumAssemblyService(
    SidecarService sidecarService,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<AlbumAssemblyService> logger)
{
    // Matches "CD1", "Disc 2", "disk3" etc. — these directories collapse to their parent.
    private static readonly Regex DiscFolderPattern = new(
        @"^(cd|disc|disk)\s*\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<IReadOnlyList<Models.SweepMatchItem>> RunSweepAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report("Loading library...");

        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

        var poolItems = await mediaPoolService.GetAllAsync();
        var allAlbums = await repository.GetAllAlbumsAsync();
        var unassignedTracks = await repository.GetUnassignedTracksAsync();

        // Phase 1: Read every track and its sidecar metadata.
        progress?.Report("Reading metadata sidecars...");
        var allTrackMeta = new List<TrackWithMeta>();
        var poolLookup = poolItems.ToDictionary(p => p.Id);

        foreach (var album in allAlbums)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return [];
            }

            var poolRootPath = ResolvePoolRoot(album, poolItems);

            foreach (var track in album.Tracks)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return [];
                }

                var absolutePath = Path.IsPathRooted(track.FilePath)
                    ? track.FilePath
                    : poolRootPath is not null
                        ? Path.Combine(poolRootPath, track.FilePath)
                        : track.FilePath;

                var sidecar = await sidecarService.ReadAsync(absolutePath);
                allTrackMeta.Add(new TrackWithMeta(
                    track, absolutePath,
                    sidecar?.Artist ?? string.Empty,
                    sidecar?.Album ?? string.Empty,
                    sidecar?.Year ?? 0,
                    sidecar?.ReleaseCandidates ?? [],
                    sidecar?.Genres ?? []));
            }
        }

        foreach (var track in unassignedTracks)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return [];
            }

            var absolutePath = track.MediaPoolId.HasValue &&
                               poolLookup.TryGetValue(track.MediaPoolId.Value, out var pool)
                ? Path.Combine(pool.RootPath, track.FilePath)
                : track.FilePath;

            var sidecar = await sidecarService.ReadAsync(absolutePath);
            allTrackMeta.Add(new TrackWithMeta(
                track, absolutePath,
                sidecar?.Artist ?? string.Empty,
                sidecar?.Album ?? string.Empty,
                sidecar?.Year ?? 0,
                sidecar?.ReleaseCandidates ?? [],
                sidecar?.Genres ?? []));
        }

        // Phase 2: Group by album root folder.
        // Disc sub-folders (CD1, Disc 2, etc.) are collapsed up to their parent so a
        // multi-disc set in separate sub-directories lands in one group.
        progress?.Report("Grouping tracks by folder...");
        var folderGroups = allTrackMeta
            .GroupBy(t => AlbumRootFor(t.AbsolutePath))
            .ToList();

        // Phase 3: For each folder group, vote for MB metadata and commit.
        // Every track in a folder belongs to that album — no thresholds, no competition.
        // Groups with no MB sidecar data are committed under the folder name and returned
        // for review so the user knows they need fingerprinting.
        var reviewItems = new List<Models.SweepMatchItem>();
        var committed = 0;

        foreach (var group in folderGroups)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return reviewItems;
            }

            var tracks = group.ToList();
            var folderPath = group.Key;
            var lastSegment = Path.GetFileName(folderPath);
            var folderName = string.IsNullOrEmpty(lastSegment) ? folderPath : lastSegment;

            var meta = VoteForAlbumMetadata(tracks, folderName);

            var dateAdded = tracks
                .Select(t => File.Exists(t.AbsolutePath) ? File.GetCreationTimeUtc(t.AbsolutePath) : DateTime.MinValue)
                .DefaultIfEmpty(DateTime.UtcNow)
                .Max();

            var sweepItem = new Models.SweepMatchItem(
                meta.MbReleaseGroupId,
                meta.ReleaseName,
                meta.ArtistName,
                meta.PrimaryType,
                meta.SecondaryTypes,
                meta.FirstReleaseDate,
                tracks.Count,
                tracks.Select(t => t.Track).ToList().AsReadOnly(),
                dateAdded,
                meta.Genres,
                meta.FallbackYear);

            progress?.Report($"Committing: {meta.ReleaseName} ({tracks.Count} tracks)");
            try
            {
                await CommitMatchAsync(sweepItem, repository, poolLookup);
                committed++;

                if (string.IsNullOrEmpty(meta.MbReleaseGroupId))
                {
                    reviewItems.Add(sweepItem);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to commit album '{Name}'", meta.ReleaseName);
            }
        }

        progress?.Report($"Done. {committed} albums assembled. {reviewItems.Count} group(s) need review.");
        return reviewItems;
    }

    private async Task CommitMatchAsync(Models.SweepMatchItem match, AlbumRepository repository,
        Dictionary<Guid, MediaPoolItem> poolLookup)
    {
        var artist = await repository.FindOrCreateArtistAsync(match.ArtistName);

        var album = (!string.IsNullOrEmpty(match.MbReleaseGroupId)
                        ? await repository.FindByReleaseGroupIdAsync(match.MbReleaseGroupId)
                        : null)
                    ?? await repository.FindAlbumByTagsAsync(match.ReleaseName, artist.Id);

        var isNew = album is null;
        if (isNew)
        {
            album = new Models.Album(match.ReleaseName, match.ArtistName, 1, (uint)match.Year)
            {
                ArtistId = artist.Id,
                DateAdded = match.DateAdded
            };
        }
        else
        {
            album!.Name = match.ReleaseName;
            if (match.Year > 0)
            {
                album.Year = (uint)match.Year;
            }

            album.ArtistId = artist.Id;
        }

        album.MbReleaseGroupId = match.MbReleaseGroupId;

        if (match.Genres.Count > 0)
        {
            album.Genres = [..match.Genres];
        }

        var trackIds = match.Tracks.Select(t => t.Id).ToList();
        await repository.AddOrUpdateAsync(album);
        await repository.MoveTracksToAlbumAsync(album.Id, trackIds);

        var removedIds = await repository.DeleteEmptyAlbumsAsync();
        foreach (var removedId in removedIds)
        {
            messageBus.Publish(new AlbumRemovedEvent(removedId));
        }

        var updated = await repository.GetAlbumByIdAsync(album.Id);
        if (updated is not null)
        {
            // Detach before mutating paths — same reason as ScanFileForAlbumAsync: a subsequent
            // SaveChanges in the same scope would otherwise write absolute paths back to the DB.
            repository.Detach(updated);
            foreach (var track in updated.Tracks)
            {
                if (track.MediaPoolId.HasValue &&
                    poolLookup.TryGetValue(track.MediaPoolId.Value, out var pool) &&
                    !Path.IsPathRooted(track.FilePath))
                {
                    track.FilePath = Path.Combine(pool.RootPath, track.FilePath);
                }
            }

            if (isNew)
            {
                messageBus.Publish(new AlbumAddedEvent(updated));
            }
            else
            {
                messageBus.Publish(new AlbumUpdatedEvent(updated));
            }
        }
    }

    // Returns the canonical album directory for a file.
    // Uses GetFullPath so that symlinks, junctions, and casing differences don't split
    // the same physical folder into two groups. Disc sub-folders (CD1, Disc 2, etc.) are
    // stripped iteratively so nested structures like Album/Disc 1/CD1 collapse correctly.
    private static string AlbumRootFor(string absolutePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(absolutePath)) ?? absolutePath;

        while (true)
        {
            var name = Path.GetFileName(dir);
            if (!string.IsNullOrEmpty(name) && DiscFolderPattern.IsMatch(name))
            {
                var parent = Path.GetDirectoryName(dir);
                if (parent is null)
                {
                    break;
                }

                dir = parent;
                continue;
            }

            break;
        }

        return dir
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToLowerInvariant();
    }

    // Votes across all tracks' release candidates to pick the plurality MB release group.
    // Each track casts at most one vote per release group (prevents multi-candidate inflation).
    // Returns a metadata record using that winner; falls back to folder name if no MB data exists.
    private static FolderAlbumMeta VoteForAlbumMetadata(IReadOnlyList<TrackWithMeta> tracks, string folderName)
    {
        var rgVotes = new Dictionary<string, int>();
        var rgInfo = new Dictionary<string, Models.ReleaseCandidate>();

        foreach (var track in tracks)
        {
            var seen = new HashSet<string>();
            foreach (var rc in track.ReleaseCandidates)
            {
                if (string.IsNullOrEmpty(rc.MbReleaseGroupId))
                {
                    continue;
                }

                if (!seen.Add(rc.MbReleaseGroupId))
                {
                    continue;
                }

                rgVotes[rc.MbReleaseGroupId] = rgVotes.GetValueOrDefault(rc.MbReleaseGroupId, 0) + 1;
                rgInfo.TryAdd(rc.MbReleaseGroupId, rc);
            }
        }

        if (rgVotes.Count == 0)
        {
            var artist = tracks
                .Where(t => !string.IsNullOrEmpty(t.Artist))
                .GroupBy(t => t.Artist)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault()?.Key ?? string.Empty;

            // Prefer the most-common album tag over the folder name — tags are authoritative.
            var albumName = tracks
                .Where(t => !string.IsNullOrEmpty(t.Album))
                .GroupBy(t => t.Album)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault()?.Key ?? folderName;

            var year = tracks
                .Where(t => t.Year > 0)
                .GroupBy(t => t.Year)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault()?.Key ?? 0;

            var genresNoMb = tracks
                .SelectMany(t => t.Genres)
                .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .ToList();

            return new FolderAlbumMeta(string.Empty, albumName, artist,
                Models.ReleaseGroupPrimaryType.Unknown, [], string.Empty, year, genresNoMb);
        }

        var winnerRgId = rgVotes.OrderByDescending(kvp => kvp.Value).First().Key;
        var winnerInfo = rgInfo[winnerRgId];

        var mbReleaseName = tracks
            .SelectMany(t => t.ReleaseCandidates.Where(rc => rc.MbReleaseGroupId == winnerRgId))
            .GroupBy(rc => rc.ReleaseName)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault()?.Key;

        var tagAlbumName = tracks
            .Where(t => !string.IsNullOrEmpty(t.Album))
            .GroupBy(t => t.Album)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault()?.Key;

        // Tags are the display-name truth. Use the tag consensus name when it overlaps
        // meaningfully with the MB name (same album, just a variant like "(Disc 2)" or
        // "(Remastered 2019)"). Only fall back to the MB name when there is no tag name
        // or the two names are genuinely unrelated.
        var releaseName = !string.IsNullOrEmpty(tagAlbumName)
                          && !string.IsNullOrEmpty(mbReleaseName)
                          && TokenOverlap(tagAlbumName, mbReleaseName) >= 0.5
            ? tagAlbumName
            : tagAlbumName ?? mbReleaseName ?? folderName;

        var genres = tracks
            .SelectMany(t => t.Genres)
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        return new FolderAlbumMeta(
            winnerRgId,
            releaseName,
            winnerInfo.ArtistName,
            winnerInfo.ReleaseGroupPrimaryType,
            winnerInfo.ReleaseGroupSecondaryTypes,
            winnerInfo.ReleaseGroupFirstReleaseDate,
            0,
            genres);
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

        return (double)bWords.Count(aWords.Contains) / Math.Max(aWords.Count, bWords.Length);
    }

    private static string? ResolvePoolRoot(Models.Album album, List<MediaPoolItem> pools)
    {
        var poolId = album.MediaPoolId;

        return poolId is null
            ? null
            : pools.FirstOrDefault(p => p.Id == poolId.Value)?.RootPath;
    }

    private record TrackWithMeta(
        Models.AlbumTrack Track,
        string AbsolutePath,
        string Artist,
        string Album,
        uint Year,
        IReadOnlyList<Models.ReleaseCandidate> ReleaseCandidates,
        IReadOnlyList<string> Genres);

    private record FolderAlbumMeta(
        string MbReleaseGroupId,
        string ReleaseName,
        string ArtistName,
        Models.ReleaseGroupPrimaryType PrimaryType,
        IReadOnlyList<Models.ReleaseGroupSecondaryType> SecondaryTypes,
        string FirstReleaseDate,
        uint FallbackYear,
        IReadOnlyList<string> Genres);
}