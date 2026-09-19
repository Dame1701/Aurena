// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
using TagLib;
using TagLib.Id3v2;
using TagLib.Mpeg4;
using Models = Albums.Plugin.Data.Models;
using File = TagLib.File;
using FileTypes = Aurena.Core.FileTypes;
using Tag = TagLib.Id3v2.Tag;

namespace Albums.Plugin.MediaScan;

internal interface ITrackScanService
{
    // Recursive: scans a directory and every sub-directory. Used by the rescan / rip / merge paths,
    // which scan a sub-tree standalone (not through the coordinator's shared walk).
    Task ScanDirectoryAsync(
        IAlbumRepository albumRepository,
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
        IAlbumRepository albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string directory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default);
}

internal sealed class TrackScanService(
    ISidecarService sidecarService,
    ILoudnessService loudnessService,
    IMemoryMessageBus messageBus,
    ILogger<TrackScanService> logger) : ITrackScanService
{
    public async Task ScanDirectoryAsync(
        IAlbumRepository albumRepository,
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
        IAlbumRepository albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string directory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter = null,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }

        var parentFolderName = Path.GetFileName(Path.GetDirectoryName(directory)) ?? string.Empty;
        await EnsureAlbumSidecarAsync(directory, parentFolderName, errors, ct);

        if (audioFiles.Count == 0)
        {
            return;
        }

        try
        {
            await ScanAlbumDirectoryAsync(
                albumRepository, unitOfWork, pool, directory, audioFiles, newAlbums, errors, reporter, ct);
        }
        catch (Exception ex)
        {
            errors.Add($"'{directory}' could not be scanned. {FriendlyError.Describe(ex)}");
            logger.LogError(ex, "Album scan failed for directory {DirectoryPath}", directory);
        }
    }

    // A directory maps to exactly one album: resolve it once, scan every track into it, then commit once.
    // The per-album commit (followed by Detach) keeps the change tracker from accumulating the whole
    // library and ensures one bad album never rolls back the albums already scanned.
    private async Task ScanAlbumDirectoryAsync(
        IAlbumRepository albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork,
        MediaPool pool,
        string absoluteDirectory,
        IReadOnlyList<string> audioFiles,
        List<Models.Album> newAlbums,
        List<string> errors,
        ScanProgressReporter? reporter,
        CancellationToken ct)
    {
        var albumSidecar = await sidecarService.ReadAlbumAsync(absoluteDirectory);
        var (album, added) = await ResolveAlbumAsync(albumRepository, pool, absoluteDirectory, albumSidecar);

        foreach (var filePath in audioFiles)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await ScanTrackIntoAlbumAsync(album, pool, filePath, errors, reporter, ct);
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

        // Detach so the change tracker doesn't accumulate every album across a full-library scan.
        // FilePaths stay pool-relative on the model and are resolved to absolute only at the point of use.
        albumRepository.Detach(album);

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

    // The album sidecar (written by EnsureAlbumSidecarAsync before any file is scanned) is the
    // authoritative source for album-level metadata; the directory name/parent are the fallback.
    private async Task<(Models.Album Album, bool Added)> ResolveAlbumAsync(
        IAlbumRepository albumRepository,
        MediaPool pool,
        string absoluteDirectory,
        Models.AlbumSidecar? albumSidecar)
    {
        var directoryInfo = new DirectoryInfo(absoluteDirectory);
        var albumName = directoryInfo.Name;
        var artistName = directoryInfo.Parent?.Name ?? "Unknown";
        uint year = 0;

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
            if (dateStr.Length >= 4 && uint.TryParse(dateStr[..4], out var sy) && sy > 0)
            {
                year = sy;
            }
        }

        var relativeDirectory = pool.ToRelative(absoluteDirectory);
        var album = await albumRepository.FindAlbumByLocationAsync(pool.Id, relativeDirectory);

        var added = false;
        if (album is null)
        {
            // The artist FK is resolved and stamped by AddOrUpdateAsync from album.Artist; no need to
            // resolve it here.
            album = new Models.Album(albumName, artistName, year)
            {
                MediaPoolId = pool.Id,
                DirectoryPath = relativeDirectory,
                DateAdded = Directory.GetCreationTime(absoluteDirectory)
            };
            added = true;
        }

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
            album.DateAdded = Directory.GetCreationTime(absoluteDirectory);
        }

        return (album, added);
    }

    private async Task ScanTrackIntoAlbumAsync(
        Models.Album album,
        MediaPool pool,
        string filePath,
        List<string> errors,
        ScanProgressReporter? reporter,
        CancellationToken ct)
    {
        reporter?.OnFileProcessed();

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

        var track = new Models.AlbumTrack(relativeFilePath)
        {
            MediaPoolId = pool.Id
        };

        var tagTitle = string.Empty;
        List<string> tagGenres = [];
        var hasAnyTag = false;
        Loudness? loudness = null;

        try
        {
            await ReadTagsWithTimeoutAsync(filePath, ct, metadata =>
            {
                tagTitle = metadata.Tag.Title ?? Path.GetFileNameWithoutExtension(filePath);
                tagGenres = metadata.Tag.Genres?.ToList() ?? [];

                track.Index = (int)metadata.Tag.Track;
                track.DiscNumber = (int)metadata.Tag.Disc;
                track.Duration = metadata.Properties.Duration;
                track.MbRecordingId = metadata.Tag.MusicBrainzTrackId;

                // The free loudness path: a file already carrying ReplayGain tags gets a measurement with
                // zero decoding. Failing that, fall back to Apple's Sound Check (iTunNORM) — the only
                // loudness data an iTunes-ripped library usually carries. Null when neither is present.
                loudness = LoudnessTags.FromReplayGain(
                               metadata.Tag.ReplayGainTrackGain, metadata.Tag.ReplayGainTrackPeak,
                               metadata.Tag.ReplayGainAlbumGain, metadata.Tag.ReplayGainAlbumPeak)
                           ?? SoundCheck.FromITunNorm(ReadITunNorm(metadata));

                hasAnyTag = !string.IsNullOrEmpty(tagTitle)
                            || !string.IsNullOrEmpty(metadata.Tag.Album)
                            || !string.IsNullOrEmpty(metadata.Tag.GetLikelyArtist())
                            || track.Index > 0
                            || metadata.Tag.Year > 0;
            });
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
        await ApplyLoudnessAsync(existingTrack ?? track, loudness);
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

            try
            {
                await ReadTagsWithTimeoutAsync(filePath, ct, metadata =>
                {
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
                });
            }
            catch (OperationCanceledException)
            {
                errors.Add($"Timed out reading tags from '{filePath}' — skipped for album metadata.");
            }
            catch (Exception ex)
            {
                errors.Add($"The tags in '{filePath}' could not be read. {FriendlyError.Describe(ex)}");
            }
        }

        if (!hasAudioFiles)
        {
            return;
        }

        var folderName = Path.GetFileName(directoryPath);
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

    // Sound Check lives in a format-specific place TagLib doesn't surface on the unified Tag: an iTunes
    // freeform atom on m4a, and an ID3v2 COMM (occasionally TXXX) frame on mp3. Both are what iTunes
    // writes. Returns null when the file carries no iTunNORM.
    private static string? ReadITunNorm(File file)
    {
        if (file.GetTag(TagTypes.Apple) is AppleTag apple)
        {
            var box = apple.GetDashBox("com.apple.iTunes", "iTunNORM");
            if (!string.IsNullOrWhiteSpace(box))
            {
                return box;
            }
        }

        if (file.GetTag(TagTypes.Id3v2) is Tag id3)
        {
            foreach (var comment in id3.GetFrames<CommentsFrame>())
            {
                if (string.Equals(comment.Description, "iTunNORM", StringComparison.OrdinalIgnoreCase))
                {
                    return comment.Text;
                }
            }

            var userText = UserTextInformationFrame.Get(id3, "iTunNORM", false);
            if (userText is not null && userText.Text.Length > 0)
            {
                return string.Join(" ", userText.Text);
            }
        }

        return null;
    }

    private static async Task ReadTagsWithTimeoutAsync(string filePath, CancellationToken ct, Action<File> read)
    {
        using var taglibCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        taglibCts.CancelAfter(TimeSpan.FromSeconds(10));
        await Task.Run(() =>
        {
            using var metadata = File.Create(new ReadOnlyFileAbstraction(filePath));
            if (metadata is null)
            {
                return;
            }

            read(metadata);
        }, taglibCts.Token);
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