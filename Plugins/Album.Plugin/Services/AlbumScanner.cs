// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Album.Plugin.Extensions;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Microsoft.Extensions.Logging;
using File = TagLib.File;

namespace Album.Plugin.Services;

internal sealed class AlbumScanner(
    IMemoryMessageBus messageBus,
    ILogger<AlbumScanner> logger)
{
    public async Task ScanAsync(
        AlbumRepository albumRepository,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        foreach (var filePath in Directory.GetFiles(absolutePath))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ProcessFileAsync(albumRepository, pool, filePath, newAlbums, errors, cacheAlbum,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                var msg = $"Error processing file '{filePath}': {ex.Message}";
                errors.Add(msg);
                logger.LogError(ex, "Album scan failed for file {FilePath}", filePath);
            }
        }

        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanAsync(albumRepository, pool, directoryPath, newAlbums, errors, cacheAlbum,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                var msg = $"Error accessing directory '{directoryPath}': {ex.Message}";
                errors.Add(msg);
                logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directoryPath);
            }
        }
    }

    private async Task ProcessFileAsync(
        AlbumRepository albumRepository,
        MediaPool pool,
        string filePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        Action<Models.Album> cacheAlbum,
        CancellationToken cancellationToken = default)
    {
        if (!FileTypes.IsSupportedFile(filePath))
        {
            return;
        }

        var fileInfo = new FileInfo(filePath);

        if (FileTypes.IsArtworkFile(filePath))
        {
            return;
        }

        messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var albumName = fileInfo.Directory?.Name ?? "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;

        var relativeFilePath = Path.GetRelativePath(pool.RootPath, filePath);
        var trackDirectory = Path.GetDirectoryName(relativeFilePath) ?? string.Empty;
        var track = new Track(relativeFilePath);

        // Run TagLib on a separate task with a timeout — it can hang on corrupt or
        // network-backed files with no way to cancel from the outside.
        using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await Task.Run(() =>
            {
                using var mediaFileMetadata = File.Create(new ReadOnlyFileAbstraction(filePath));
                if (mediaFileMetadata is not null)
                {
                    if (!string.IsNullOrWhiteSpace(mediaFileMetadata.Tag.Album))
                    {
                        albumName = mediaFileMetadata.Tag.Album;
                    }

                    year = mediaFileMetadata.Tag.Year;
                    disc = mediaFileMetadata.Tag.Disc;
                    var likelyArtist = mediaFileMetadata.Tag.GetLikelyArtist();
                    if (!string.IsNullOrWhiteSpace(likelyArtist))
                    {
                        artistName = likelyArtist;
                    }

                    track.Name = mediaFileMetadata.Tag.Title ?? track.Name;
                    track.Index = (int)mediaFileMetadata.Tag.Track;
                    track.DiscNumber = (int)mediaFileMetadata.Tag.Disc;
                    track.Duration = mediaFileMetadata.Properties.Duration;
                    track.MbRecordingId = mediaFileMetadata.Tag.MusicBrainzTrackId;
                }
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        var sidecar = await TrackSidecarStore.ReadAsync(filePath);
        if (sidecar is not null)
        {
            track.Sidecar = sidecar;
            if (string.IsNullOrEmpty(track.MbRecordingId) && !string.IsNullOrEmpty(sidecar.MbRecordingId))
            {
                track.MbRecordingId = sidecar.MbRecordingId;
            }
        }

        var artist = await albumRepository.FindOrCreateArtistAsync(artistName);
        track.MediaPoolId = pool.Id;

        var added = false;
        var album = await albumRepository.FindAlbumByTagsAsync(albumName, artist.Id);
        if (album is null && !string.IsNullOrEmpty(trackDirectory))
        {
            album = await albumRepository.FindAlbumByNameInDirectoryAsync(albumName, trackDirectory);
        }

        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year)
            {
                ArtistId = artist.Id
            };

            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        // Deduplicate by file path — track.FilePath is the full relative path from pool root.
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

        // Detach from EF tracking before mutating paths. Without this, EF's identity map
        // returns this same object on the next FindAlbumByTagsAsync call (for the next
        // track in the same album), and the subsequent SaveChanges would write the absolute
        // paths back to the DB — breaking deduplication on every rescan.
        albumRepository.Detach(album);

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