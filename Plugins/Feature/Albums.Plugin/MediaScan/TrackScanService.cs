// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Aurena.UI.Common;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;
using FileTypes = Aurena.Core.FileTypes;

namespace Albums.Plugin.MediaScan;

internal interface ITrackScanService
{
    // Recursive: scans a directory and every sub-directory. Used by the rescan / rip / merge paths,
    // which scan a sub-tree standalone (not through the coordinator's shared walk).
    Task ScanDirectoryAsync(
        IAlbumWriter albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default);

    // Single directory, no recursion: scans the supplied audio files into one album. The scan
    // coordinator owns the directory walk and calls this once per directory.
    Task ScanDirectoryFilesAsync(
        IAlbumWriter albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string directory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default);
}

// Orchestrates the scan of one folder into one album: the decisions live in AlbumResolver, TrackMetadata and
// AlbumSidecarBaseline, the tag reading in ITagReader; this class sequences them and owns the persistence.
internal sealed class TrackScanService(
    ISidecarService sidecarService,
    ITagReader tagReader,
    ILoudnessService loudnessService,
    IMemoryMessageBus messageBus,
    ILogger<TrackScanService> logger) : ITrackScanService
{
    public async Task ScanDirectoryAsync(
        IAlbumWriter albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string absolutePath,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }

        var audioFiles = Directory.GetFiles(absolutePath)
            .Where(f => FileTypes.IsSupportedFile(f) && !FileTypes.IsArtworkFile(f))
            .ToList();

        await ScanDirectoryFilesAsync(
            albumRepository, unitOfWork, pool, absolutePath, audioFiles, newAlbums, errors, reporter, ct);

        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await ScanDirectoryAsync(
                    albumRepository, unitOfWork, pool, directoryPath, newAlbums, errors, reporter, ct);
            }
            catch (Exception ex)
            {
                errors.Add($"'{directoryPath}' could not be read. {FriendlyError.Describe(ex)}");
                logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directoryPath);
            }
        }
    }

    public async Task ScanDirectoryFilesAsync(
        IAlbumWriter albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string directory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested || audioFiles.Count == 0)
        {
            return;
        }

        try
        {
            await ScanAlbumDirectoryAsync(
                albumRepository, unitOfWork, pool, directory, audioFiles, newAlbums, errors, reporter, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The scan was stopped: the unsaved album is dropped, and a stop is not an error to report.
        }
        catch (Exception ex)
        {
            errors.Add($"'{directory}' could not be scanned. {FriendlyError.Describe(ex)}");
            logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directory);
        }
    }

    // A directory maps to exactly one album: resolve it once, scan every track into it, then commit once.
    // The per-album commit (followed by Release) keeps the change tracker from accumulating the whole
    // library and ensures one bad album never rolls back the albums already scanned.
    private async Task ScanAlbumDirectoryAsync(
        IAlbumWriter albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string absoluteDirectory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter,
        CancellationToken ct)
    {
        var tagsRead = await EnsureAlbumSidecarAsync(absoluteDirectory, audioFiles, errors, ct);
        var albumSidecar = await sidecarService.ReadAlbumAsync(absoluteDirectory);
        var (album, added) = await AlbumResolver.FindOrCreateAsync(albumRepository, pool, absoluteDirectory, albumSidecar);
        AlbumResolver.ApplySidecar(album, albumSidecar, absoluteDirectory);

        foreach (var filePath in audioFiles)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await ScanTrackIntoAlbumAsync(
                    album, pool, filePath, tagsRead.GetValueOrDefault(filePath), errors, reporter, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"'{filePath}' could not be scanned. {FriendlyError.Describe(ex)}");
                logger.LogError(ex, "Album scan failed for file {FilePath}", filePath);
            }
        }

        if (added && album.Tracks.Count == 0)
        {
            return;
        }

        await albumRepository.AddOrUpdateAsync(album);
        var changes = await unitOfWork.SaveChangesAsync(ct);

        // Release the album so the change tracker doesn't accumulate every album across a full-library scan.
        // FilePaths stay pool-relative on the model and are resolved to absolute only at the point of use.
        albumRepository.Release(album);

        album.MediaPool = pool;

        if (added)
        {
            newAlbums.Add(album);
            messageBus.Publish(new AlbumAddedEvent(Models.AlbumSnapshot.From(album)));
        }
        else if (changes > 0)
        {
            // Only an album the re-scan actually changed (a track added/edited/removed) is worth
            // republishing — SaveChanges returning 0 means nothing persisted, so a clean re-scan
            // stays silent instead of churning subscribers. The per-track found rows are reported as each
            // track is scanned (see ScanTrackIntoAlbumAsync); this event is the album-level domain fan-out.
            messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(album)));
        }
    }

    private async Task ScanTrackIntoAlbumAsync(
        Models.Album album,
        MediaPool pool,
        string filePath,
        EmbeddedTags? alreadyRead,
        List<string> errors,
        ScanProgressReporter? reporter,
        CancellationToken ct)
    {
        reporter?.OnFileProcessed();
        ct.ThrowIfCancellationRequested();

        var relativeFilePath = pool.ToRelative(filePath);

        // One stat of the file (ticks + size from the same FileInfo). If it matches the signature stored on
        // the existing track, the file is unchanged since the last scan — its tags and sidecar were read into
        // that row then, so there is nothing to re-read. Skips the TagLib parse + sidecar read that ran for
        // every file on every scan and dominated a re-scan of a large library.
        //
        // …unless the track's sidecar has gone missing (deleted by hand, or never written because the file
        // carried no tags when it was first scanned). The sidecar is the authoritative metadata store, so a
        // rescan is what has to put it back — and since an unchanged file never trips the signature again,
        // skipping here would leave it missing however many times the album is rescanned. The probe is a
        // File.Exists, far cheaper than the parse it guards, and only a genuinely missing sidecar pays for
        // the full re-read. (EnsureAlbumSidecarAsync already restores album.json this way.)
        var backingFile = new FileInfo(filePath);
        var modifiedTicks = backingFile.LastWriteTimeUtc.Ticks;
        var sizeBytes = backingFile.Length;

        var existingTrack = album.Tracks.FirstOrDefault(t => t.FilePath == relativeFilePath);
        if (existingTrack is not null
            && existingTrack.FileModifiedTicks == modifiedTicks
            && existingTrack.FileSizeBytes == sizeBytes
            && sidecarService.Exists(filePath))
        {
            return;
        }

        var tags = alreadyRead;
        if (tags is null)
        {
            try
            {
                tags = await tagReader.ReadAsync(filePath, ct);
            }
            catch (TimeoutException)
            {
                errors.Add($"Timed out reading tags from '{filePath}' — file skipped.");
            }
        }

        // Track sidecar is the authoritative source for recording-level metadata.
        var sidecar = await sidecarService.ReadAsync(filePath);

        // Write track sidecar baseline if none exists. Track-level fields only.
        if (sidecar is null && tags is not null && TrackMetadata.HasAnyTag(tags, filePath))
        {
            sidecar = TrackMetadata.BaselineSidecar(tags, filePath);
            await sidecarService.WriteAsync(filePath, sidecar);
        }

        var facts = TrackMetadata.Merge(tags, filePath, sidecar);

        var track = new Models.AlbumTrack(relativeFilePath)
        {
            MediaPoolId = pool.Id,
            Index = facts.Index,
            DiscNumber = facts.DiscNumber,
            Duration = facts.Duration,
            MbRecordingId = facts.MbRecordingId
        };
        if (facts.Name is not null)
        {
            track.Name = facts.Name;
        }

        if (existingTrack is null)
        {
            track.FileModifiedTicks = modifiedTicks;
            track.FileSizeBytes = sizeBytes;
            album.Tracks.Add(track);
        }
        else
        {
            existingTrack.Name = track.Name;
            existingTrack.Index = track.Index;
            existingTrack.DiscNumber = track.DiscNumber;
            existingTrack.Duration = track.Duration;
            existingTrack.MbRecordingId = track.MbRecordingId;
            // Refresh the signature so the next scan recognises this now-current file and skips it.
            existingTrack.FileModifiedTicks = modifiedTicks;
            existingTrack.FileSizeBytes = sizeBytes;
        }

        // Surface this file as its own found-list row — new tracks as Added, changed ones as Updated — so the
        // Scan tab lists individual files as they are found, the per-file granularity the loudness pass has.
        // An unchanged file returned above the signature check, so it never reaches here: a clean re-scan stays
        // silent. Reported on the staged row (the existing one on a re-scan, else the one just built).
        reporter?.OnTrackFound(
            album, existingTrack ?? track,
            existingTrack is null ? MediaScanItemStatus.Added : MediaScanItemStatus.Updated);

        // Loudness is keyed by the persisted track's id, so store it against the existing row on a re-scan
        // rather than the throwaway one we just built.
        await ApplyLoudnessAsync(existingTrack ?? track, tags?.Loudness);
    }

    private async Task ApplyLoudnessAsync(Models.AlbumTrack track, Loudness? loudness)
    {
        if (loudness is null)
        {
            return;
        }

        // Only write when the tag-derived measurement actually differs from what's stored, so a re-scan of
        // an already-tagged library doesn't churn the store or flood the change event.
        if (loudnessService.GetLoudness(track.SourceId, track.Id) != loudness)
        {
            await loudnessService.SetLoudnessAsync(track.SourceId, track.Id, loudness);
        }
    }

    // A folder with no album sidecar gets one from what its tracks' tags agree on. The tags read to work that
    // out are handed back so the per-track scan does not parse each file a second time.
    private async Task<IReadOnlyDictionary<string, EmbeddedTags>> EnsureAlbumSidecarAsync(
        string directoryPath,
        IReadOnlyList<string> audioFiles,
        List<string> errors,
        CancellationToken ct)
    {
        Dictionary<string, EmbeddedTags> tagsRead = [];
        if (await sidecarService.ReadAlbumAsync(directoryPath) is not null)
        {
            return tagsRead;
        }

        foreach (var filePath in audioFiles)
        {
            if (ct.IsCancellationRequested)
            {
                return tagsRead;
            }

            try
            {
                tagsRead[filePath] = await tagReader.ReadAsync(filePath, ct);
            }
            catch (OperationCanceledException)
            {
                return tagsRead;
            }
            catch (TimeoutException)
            {
                errors.Add($"Timed out reading tags from '{filePath}' — skipped for album metadata.");
            }
            catch (Exception ex)
            {
                errors.Add($"The tags in '{filePath}' could not be read. {FriendlyError.Describe(ex)}");
            }
        }

        var parentFolderName = Path.GetFileName(Path.GetDirectoryName(directoryPath)) ?? string.Empty;
        await sidecarService.WriteAlbumAsync(
            directoryPath,
            AlbumSidecarBaseline.From(tagsRead.Values, Path.GetFileName(directoryPath), parentFolderName));

        return tagsRead;
    }
}
