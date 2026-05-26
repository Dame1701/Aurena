// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;
using File = TagLib.File;

namespace Album.Plugin.MediaScan;

internal interface ITrackScanService
{
    Task ScanDirectoryAsync(
        IAlbumRepository albumRepository,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken ct = default);
}

internal sealed class TrackScanService(
    ISidecarService sidecarService,
    IMemoryMessageBus messageBus,
    ILogger<TrackScanService> logger) : ITrackScanService
{
    public async Task ScanDirectoryAsync(
        IAlbumRepository albumRepository,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }

        var parentFolderName = Path.GetFileName(Path.GetDirectoryName(absolutePath)) ?? string.Empty;
        await EnsureAlbumSidecarAsync(absolutePath, parentFolderName, errors, ct);

        foreach (var filePath in Directory.GetFiles(absolutePath))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanFileForAlbumAsync(albumRepository, pool, filePath, newAlbums, errors, cacheAlbum, ct);
            }
            catch (Exception ex)
            {
                errors.Add($"Error processing file '{filePath}': {ex.Message}");
                logger.LogError(ex, "Album scan failed for file {FilePath}", filePath);
            }
        }


        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanDirectoryAsync(albumRepository, pool, directoryPath, newAlbums, errors, cacheAlbum, ct);
            }
            catch (Exception ex)
            {
                errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
                logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directoryPath);
            }
        }
    }

    private async Task ScanFileForAlbumAsync(
        IAlbumRepository albumRepository,
        MediaPool pool,
        string filePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken ct)
    {
        if (!FileTypes.IsSupportedFile(filePath) || FileTypes.IsArtworkFile(filePath))
        {
            return;
        }

        messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var fileInfo = new FileInfo(filePath);
        var albumDirectory = fileInfo.DirectoryName ?? string.Empty;
        var albumName = fileInfo.Directory?.Name ?? "Unknown";
        var artistName = fileInfo.Directory?.Parent?.Name ?? "Unknown";
        uint year = 0;
        uint disc = 1;
        var hasAnyTag = false;
        var tagTitle = string.Empty;
        var tagArtist = string.Empty;
        var tagAlbum = string.Empty;
        var tagYear = 0u;
        List<string> tagGenres = [];

        var relativeFilePath = Path.GetRelativePath(pool.RootPath, filePath);
        var trackDirectory = Path.GetDirectoryName(relativeFilePath) ?? string.Empty;
        var track = new Models.AlbumTrack(relativeFilePath);

        // Album sidecar is the authoritative source for album-level metadata.
        // Read it before tags so tags are only used as a fallback.
        var albumSidecar = await sidecarService.ReadAlbumAsync(albumDirectory);
        if (albumSidecar is not null)
        {
            if (!string.IsNullOrEmpty(albumSidecar.ReleaseName))
            {
                albumName = albumSidecar.ReleaseName;
            }

            if (!string.IsNullOrEmpty(albumSidecar.ArtistName))
            {
                artistName = albumSidecar.ArtistName;
            }

            var dateStr = !string.IsNullOrEmpty(albumSidecar.OriginalReleaseDate)
                ? albumSidecar.OriginalReleaseDate
                : albumSidecar.ReleaseDate;
            if (dateStr?.Length >= 4 && uint.TryParse(dateStr[..4], out var sy) && sy > 0)
            {
                year = sy;
            }
        }

        // TagLib can hang on corrupt or network-backed files; enforce a hard timeout.
        using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await Task.Run(() =>
            {
                using var metadata = File.Create(new ReadOnlyFileAbstraction(filePath));
                if (metadata is null)
                {
                    return;
                }

                tagAlbum = metadata.Tag.Album ?? string.Empty;
                tagArtist = metadata.Tag.GetLikelyArtist() ?? string.Empty;
                tagTitle = metadata.Tag.Title ?? string.Empty;
                tagYear = metadata.Tag.Year;
                tagGenres = metadata.Tag.Genres?.ToList() ?? [];
                disc = metadata.Tag.Disc;

                track.Index = (int)metadata.Tag.Track;
                track.DiscNumber = (int)metadata.Tag.Disc;
                track.Duration = metadata.Properties.Duration;
                track.MbRecordingId = metadata.Tag.MusicBrainzTrackId;

                hasAnyTag = !string.IsNullOrEmpty(tagTitle) || !string.IsNullOrEmpty(tagArtist)
                                                            || !string.IsNullOrEmpty(tagAlbum) || track.Index > 0 ||
                                                            tagYear > 0;

                // Only apply album-level tag data when no album sidecar exists.
                if (albumSidecar is null)
                {
                    if (!string.IsNullOrWhiteSpace(tagAlbum))
                    {
                        albumName = tagAlbum;
                    }

                    if (!string.IsNullOrWhiteSpace(tagArtist))
                    {
                        artistName = tagArtist;
                    }

                    if (tagYear > 0)
                    {
                        year = tagYear;
                    }
                }
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        // Track sidecar is the authoritative source for recording-level metadata.
        var sidecar = await sidecarService.ReadAsync(filePath);

        // Write track sidecar baseline if none exists. Track-level fields only.
        if (sidecar is null && hasAnyTag)
        {
            sidecar = new Models.TrackSidecar
            {
                Title = tagTitle,
                TrackNumber = (uint)track.Index,
                DiscNumber = (uint)track.DiscNumber > 0 ? (uint)track.DiscNumber : 1,
                MbRecordingId = track.MbRecordingId ?? string.Empty,
                Genres = tagGenres
            };
            await sidecarService.WriteAsync(filePath, sidecar);
        }

        if (sidecar is not null)
        {
            track.Sidecar = sidecar;
            if (!string.IsNullOrEmpty(sidecar.MbRecordingId))
            {
                track.MbRecordingId = sidecar.MbRecordingId;
            }

            if (!string.IsNullOrEmpty(sidecar.Title))
            {
                track.Name = sidecar.Title;
            }

            if (sidecar.TrackNumber > 0)
            {
                track.Index = (int)sidecar.TrackNumber;
            }

            if (sidecar.DiscNumber > 0)
            {
                track.DiscNumber = (int)sidecar.DiscNumber;
            }
        }
        else if (!string.IsNullOrEmpty(tagTitle))
        {
            track.Name = tagTitle;
        }
        else
        {
            track.Name = Path.GetFileNameWithoutExtension(filePath);
        }

        var artist = await albumRepository.FindOrCreateArtistAsync(artistName);
        track.MediaPoolId = pool.Id;

        Models.Album? album;
        if (!string.IsNullOrEmpty(trackDirectory))
        {
            album = await albumRepository.FindAlbumByNameInDirectoryAsync(albumName, trackDirectory);
        }
        else
        {
            album = await albumRepository.FindAlbumByTagsAsync(albumName, artist.Id);
        }

        var added = false;
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year)
            {
                ArtistId = artist.Id,
                DateAdded = Directory.GetCreationTime(albumDirectory)
            };
            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        if (albumSidecar is not null)
        {
            if (!string.IsNullOrEmpty(albumSidecar.MbReleaseGroupId))
            {
                album.MbReleaseGroupId = albumSidecar.MbReleaseGroupId;
            }

            if (albumSidecar.Genres.Count > 0)
            {
                album.Genres = albumSidecar.Genres;
            }
        }

        if (album.DateAdded == default)
        {
            album.DateAdded = Directory.GetCreationTime(albumDirectory);
        }

        var existingTrack = album.Tracks.FirstOrDefault(t => t.FilePath == track.FilePath);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }
        else
        {
            existingTrack.Name = track.Name;
            existingTrack.Index = track.Index;
            existingTrack.DiscNumber = track.DiscNumber;
            existingTrack.Duration = track.Duration;
            existingTrack.MbRecordingId = track.MbRecordingId;
        }

        var removedTrackIds = await albumRepository.AddOrUpdateAsync(album);
        if (removedTrackIds.Count > 0)
        {
            messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToArray()));
        }

        // Detach before mutating paths. Without this, EF's identity map returns this same
        // object on the next FindAlbumByTagsAsync call (for the next track in the same album),
        // and the subsequent SaveChanges would write the absolute paths back to the DB.
        albumRepository.Detach(album);

        album.MediaPool = pool;
        foreach (var t in album.Tracks)
        {
            if (!Path.IsPathRooted(t.FilePath))
            {
                t.FilePath = Path.Combine(pool.RootPath, t.FilePath);
            }
        }

        cacheAlbum(album);

        if (added)
        {
            newAlbums.Add(album);
            messageBus.Publish(new AlbumAddedEvent(album));
        }
        else
        {
            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private async Task EnsureAlbumSidecarAsync(
        string directoryPath,
        string defaultArtist,
        List<string> errors,
        CancellationToken ct)
    {
        if (await sidecarService.ReadAlbumAsync(directoryPath) is not null)
        {
            return;
        }

        var albumNames = new List<string>();
        var artistNames = new List<string>();
        var years = new List<uint>();
        var genres = new List<string>();
        var hasAudioFiles = false;

        foreach (var filePath in Directory.GetFiles(directoryPath))
        {
            if (!FileTypes.IsSupportedFile(filePath) || FileTypes.IsArtworkFile(filePath))
            {
                continue;
            }

            hasAudioFiles = true;

            if (ct.IsCancellationRequested)
            {
                return;
            }

            using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await Task.Run(() =>
                {
                    using var metadata = File.Create(new ReadOnlyFileAbstraction(filePath));
                    if (metadata is null)
                    {
                        return;
                    }

                    var tagAlbum = metadata.Tag.Album;
                    var tagArtist = metadata.Tag.GetLikelyArtist();

                    if (!string.IsNullOrWhiteSpace(tagAlbum))
                    {
                        albumNames.Add(tagAlbum);
                    }

                    if (!string.IsNullOrWhiteSpace(tagArtist))
                    {
                        artistNames.Add(tagArtist);
                    }

                    if (metadata.Tag.Year > 0)
                    {
                        years.Add(metadata.Tag.Year);
                    }

                    genres.AddRange(metadata.Tag.Genres?.ToList() ?? []);
                }, taglibCts.Token);
            }
            catch (OperationCanceledException)
            {
                errors.Add($"Timed out reading tags from '{filePath}' — skipped for album metadata.");
            }
            catch (Exception ex)
            {
                errors.Add($"Error reading tags from '{filePath}': {ex.Message}");
            }
        }

        if (!hasAudioFiles)
        {
            return;
        }

        var folderName = Path.GetFileName(directoryPath) ?? string.Empty;
        var majorityYear = MajorityValue(years);
        var topGenres = genres
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        await sidecarService.WriteAlbumAsync(directoryPath, new Models.AlbumSidecar
        {
            ReleaseName = Majority(albumNames) ?? folderName,
            ArtistName = Majority(artistNames) ?? defaultArtist,
            ReleaseDate = majorityYear > 0 ? majorityYear.ToString() : string.Empty,
            OriginalReleaseDate = majorityYear > 0 ? majorityYear.ToString() : string.Empty,
            Genres = topGenres
        });
    }

    private static string? Majority(List<string> values)
    {
        return values.Count == 0
            ? null
            : values.GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .First().Key;
    }

    private static uint MajorityValue(List<uint> values)
    {
        return values.Count == 0
            ? 0u
            : values.GroupBy(v => v)
                .OrderByDescending(g => g.Count())
                .First().Key;
    }

    private sealed class ReadOnlyFileAbstraction(string path) : File.IFileAbstraction
    {
        public string Name => path;
        public Stream ReadStream => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        public Stream WriteStream => throw new NotSupportedException();

        public void CloseStream(Stream stream)
        {
            stream.Close();
        }
    }
}