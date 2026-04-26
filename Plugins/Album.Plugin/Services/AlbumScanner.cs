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
using Microsoft.Extensions.Logging;
using File = TagLib.File;

namespace Album.Plugin.Services;

internal sealed class AlbumScanner(
    IMemoryMessageBus messageBus,
    IArtworkService artworkService,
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
            if (fileInfo.Directory is not null)
            {
                var relDir = Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName);
                artworkService.AddArtworkPath(relDir, fileInfo.FullName);
            }

            return;
        }

        messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var albumName = "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;

        if (fileInfo.Directory is not null)
        {
            albumName = fileInfo.Directory.Name;
        }

        var track = new Track(fileInfo.Name);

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
                    if (mediaFileMetadata.Tag.Album is not null)
                    {
                        albumName = mediaFileMetadata.Tag.Album;
                    }

                    year = mediaFileMetadata.Tag.Year;
                    disc = mediaFileMetadata.Tag.Disc;
                    artistName = mediaFileMetadata.Tag.GetLikelyArtist();
                    track.Name = mediaFileMetadata.Tag.Title ?? track.Name;
                    track.Index = (int)mediaFileMetadata.Tag.Track;
                    track.DiscNumber = (int)mediaFileMetadata.Tag.Disc;
                    track.Duration = mediaFileMetadata.Properties.Duration;
                }
            }, taglibCts.Token);
        }
        catch (OperationCanceledException)
        {
            errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
        }

        var relativeDir = fileInfo.Directory is not null
            ? Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName)
            : string.Empty;

        var added = false;
        var album = await albumRepository.FindAlbumByDirectoryAsync(relativeDir, pool.Id);
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year, relativeDir)
            {
                MediaPoolId = pool.Id
            };

            var absoluteDir = Path.Combine(pool.RootPath, relativeDir);
            var artworkPath = FileTypes.CreateArtworkFilename(absoluteDir);
            if (System.IO.File.Exists(artworkPath))
            {
                album.ArtworkPath = artworkPath;
            }

            added = true;
        }

        album.Disc = disc;
        album.Year = year;
        album.DirectoryPath = relativeDir;

        // Deduplicate by file path only — name-based deduplication would silently
        // drop legitimate same-titled tracks (e.g., same title across disc numbers).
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
        }

        var removedTrackIds = await albumRepository.AddOrUpdateAsync(album);
        if (removedTrackIds.Count > 0)
        {
            messageBus.Publish(new TracksRemovedEvent(removedTrackIds.ToArray()));
        }

        // Detach from EF tracking before mutating paths. Without this, EF's identity map
        // returns this same object on the next FindAlbumByDirectoryAsync call (for the next
        // track in the same album), and the subsequent SaveChanges would write the absolute
        // paths back to the DB — breaking deduplication on every rescan.
        albumRepository.Detach(album);

        var resolvedDir = Path.Combine(pool.RootPath, relativeDir);
        album.DirectoryPath = resolvedDir;
        foreach (var t in album.Tracks)
        {
            if (!Path.IsPathRooted(t.FilePath))
            {
                t.FilePath = Path.Combine(resolvedDir, t.FilePath);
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