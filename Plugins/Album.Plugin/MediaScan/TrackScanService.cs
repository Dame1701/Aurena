// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.Metadata;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;
using File = TagLib.File;

namespace Album.Plugin.MediaScan;

public sealed class TrackScanService(
    SidecarService sidecarService,
    IMemoryMessageBus messageBus,
    ILogger<TrackScanService> logger)
{
    internal async Task ScanDirectoryAsync(
        AlbumRepository albumRepository,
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
        AlbumRepository albumRepository,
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
        var albumName = fileInfo.Directory?.Name ?? "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;
        var hasAnyTag = false;
        var tagTitle = string.Empty;
        var tagArtist = string.Empty;
        var tagAlbum = string.Empty;

        var relativeFilePath = Path.GetRelativePath(pool.RootPath, filePath);
        var trackDirectory = Path.GetDirectoryName(relativeFilePath) ?? string.Empty;
        var track = new Models.AlbumTrack(relativeFilePath);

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
                if (!string.IsNullOrWhiteSpace(tagAlbum))
                {
                    albumName = tagAlbum;
                    hasAnyTag = true;
                }

                year = metadata.Tag.Year;
                disc = metadata.Tag.Disc;
                tagArtist = metadata.Tag.GetLikelyArtist() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(tagArtist))
                {
                    artistName = tagArtist;
                    hasAnyTag = true;
                }

                tagTitle = metadata.Tag.Title ?? string.Empty;
                if (!string.IsNullOrEmpty(tagTitle))
                {
                    track.Name = tagTitle;
                    hasAnyTag = true;
                }

                track.Index = (int)metadata.Tag.Track;
                track.DiscNumber = (int)metadata.Tag.Disc;
                track.Duration = metadata.Properties.Duration;
                track.MbRecordingId = metadata.Tag.MusicBrainzTrackId;

                if (year > 0 || track.Index > 0)
                {
                    hasAnyTag = true;
                }
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        var sidecar = await sidecarService.ReadAsync(filePath);

        if (sidecar is null && hasAnyTag)
        {
            sidecar = new Models.TrackSidecar
            {
                Title = tagTitle,
                Artist = tagArtist,
                Album = tagAlbum,
                Year = year,
                TrackNumber = (uint)track.Index,
                DiscNumber = (uint)track.DiscNumber,
                MbRecordingId = track.MbRecordingId ?? string.Empty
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

            if (!string.IsNullOrEmpty(sidecar.Album))
            {
                albumName = sidecar.Album;
            }

            if (!string.IsNullOrEmpty(sidecar.Artist))
            {
                artistName = sidecar.Artist;
            }

            if (sidecar.Year > 0)
            {
                year = sidecar.Year;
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

        var artist = await albumRepository.FindOrCreateArtistAsync(artistName);
        track.MediaPoolId = pool.Id;

        var album = await albumRepository.FindAlbumByTagsAsync(albumName, artist.Id);
        if (album is null && !string.IsNullOrEmpty(trackDirectory))
        {
            album = await albumRepository.FindAlbumByNameInDirectoryAsync(albumName, trackDirectory);
        }

        var added = false;
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year) { ArtistId = artist.Id };
            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        // Deduplicate by relative file path.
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