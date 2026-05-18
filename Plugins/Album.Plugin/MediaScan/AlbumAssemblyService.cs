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

public interface IAlbumAssemblyService
{
    Task<IReadOnlyList<Models.SweepMatchItem>> RunSweepAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);
}

internal class AlbumAssemblyService(
    ISidecarService sidecarService,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<AlbumAssemblyService> logger) : IAlbumAssemblyService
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
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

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
                allTrackMeta.Add(new TrackWithMeta(track, absolutePath, sidecar?.Genres ?? []));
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
            allTrackMeta.Add(new TrackWithMeta(track, absolutePath, sidecar?.Genres ?? []));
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

            // Read the album sidecar from the case-preserved directory path.
            var albumDir = AlbumDirectoryFor(tracks.First().AbsolutePath);
            var albumSidecar = await sidecarService.ReadAlbumAsync(albumDir);

            var meta = VoteForAlbumMetadata(tracks, folderName, albumSidecar);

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

    private async Task CommitMatchAsync(Models.SweepMatchItem match, IAlbumRepository repository,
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

    // Case-preserved album directory — used for file I/O (sidecar reads/writes).
    private static string AlbumDirectoryFor(string absolutePath)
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

        return dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    // Lowercased/normalised album root — used only as a grouping key.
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

    // Resolves album metadata for a folder group.
    // Primary source: album sidecar. Fallback: vote across track sidecars (backward compat).
    private static FolderAlbumMeta VoteForAlbumMetadata(
        IReadOnlyList<TrackWithMeta> tracks, string folderName, Models.AlbumSidecar? albumSidecar)
    {
        // Album sidecar with MB data is fully authoritative — no voting needed.
        if (albumSidecar is not null && !string.IsNullOrEmpty(albumSidecar.MbReleaseGroupId))
        {
            var genres = albumSidecar.Genres.Count > 0
                ? albumSidecar.Genres
                : AggregateGenres(tracks);

            return new FolderAlbumMeta(
                albumSidecar.MbReleaseGroupId,
                !string.IsNullOrEmpty(albumSidecar.ReleaseName) ? albumSidecar.ReleaseName : folderName,
                albumSidecar.ArtistName,
                Models.ReleaseGroupPrimaryType.Unknown,
                [],
                albumSidecar.OriginalReleaseDate,
                0,
                genres);
        }

        // Album sidecar without MB data: use its fields as the base without voting.
        if (albumSidecar is not null)
        {
            var dateStr = !string.IsNullOrEmpty(albumSidecar.OriginalReleaseDate)
                ? albumSidecar.OriginalReleaseDate
                : albumSidecar.ReleaseDate;
            var year = dateStr?.Length >= 4 && uint.TryParse(dateStr[..4], out var y) ? y : 0;
            var genres = albumSidecar.Genres.Count > 0
                ? albumSidecar.Genres
                : AggregateGenres(tracks);

            return new FolderAlbumMeta(
                string.Empty,
                !string.IsNullOrEmpty(albumSidecar.ReleaseName) ? albumSidecar.ReleaseName : folderName,
                albumSidecar.ArtistName,
                Models.ReleaseGroupPrimaryType.Unknown,
                [],
                albumSidecar.OriginalReleaseDate,
                year,
                genres);
        }

        // No album sidecar — fall back to folder name. The user should rescan to generate one.
        return new FolderAlbumMeta(string.Empty, folderName, string.Empty,
            Models.ReleaseGroupPrimaryType.Unknown, [], string.Empty, 0, AggregateGenres(tracks));
    }

    private static List<string> AggregateGenres(IReadOnlyList<TrackWithMeta> tracks)
    {
        return tracks
            .SelectMany(t => t.Genres)
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();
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