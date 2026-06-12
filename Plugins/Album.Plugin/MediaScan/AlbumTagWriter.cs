// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Audora.Core.MessageBus;
using Audora.Infrastructure.Data;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;
using File = TagLib.File;

namespace Album.Plugin.MediaScan;

internal interface IAlbumTagWriter
{
    Task SaveTagsAsync(SaveTrackTagsRequestedEvent e, IAlbumRepository albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork);
}

internal interface ISidecarTagWriter
{
    Task WriteTagsFromSidecarsAsync(
        IReadOnlyList<(string AbsPath, string TrackName, Models.TrackSidecar? Sidecar)> tracks,
        Models.AlbumSidecar? albumSidecar,
        IProgress<(int Current, string TrackName)> progress,
        CancellationToken ct);
}

internal sealed class AlbumTagWriter(IMemoryMessageBus messageBus, ILogger<AlbumTagWriter> logger)
    : IAlbumTagWriter, ISidecarTagWriter
{
    public async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e, IAlbumRepository albumRepository,
        IUnitOfWork<AlbumContext> unitOfWork)
    {
        if (e.Collection is not Models.Album album)
        {
            return;
        }

        // Write tags to each file then immediately re-read them back. The re-read
        // values are what gets persisted to the database, so we only commit what
        // the file actually contains.
        var verified =
            new Dictionary<string, (string TrackName, int TrackIndex, string AlbumName, string AlbumArtist, uint
                AlbumYear)>(StringComparer.OrdinalIgnoreCase);

        foreach (var update in e.TrackUpdates)
        {
            if (!System.IO.File.Exists(update.FilePath))
            {
                logger.LogWarning("Tag write skipped: file not found at '{FilePath}'", update.FilePath);
                continue;
            }

            try
            {
                var read = await Task
                    .Run<(string TrackName, int TrackIndex, string AlbumName, string AlbumArtist, uint AlbumYear)
                        ?>(() =>
                    {
                        using (var file = File.Create(update.FilePath))
                        {
                            if (file is null)
                            {
                                return null;
                            }

                            file.Tag.Title = update.TrackName;
                            file.Tag.Track = (uint)update.TrackIndex;
                            file.Tag.Album = e.NewCollectionName;
                            file.Tag.AlbumArtists = [e.NewCollectionArtist];
                            file.Tag.Year = e.NewCollectionYear;
                            file.Save();
                        }

                        using var verify = File.Create(update.FilePath);
                        if (verify is null)
                        {
                            return null;
                        }

                        return (
                            TrackName: verify.Tag.Title ?? string.Empty,
                            TrackIndex: (int)verify.Tag.Track,
                            AlbumName: verify.Tag.Album ?? string.Empty,
                            AlbumArtist: verify.Tag.GetLikelyArtist(),
                            AlbumYear: verify.Tag.Year
                        );
                    });

                if (read is not null)
                {
                    verified[update.FilePath] = read.Value;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to write tags to '{FilePath}'", update.FilePath);
            }
        }

        if (verified.Count == 0)
        {
            return;
        }

        // Persist only what was confirmed written. Load the DB record separately so
        // we don't overwrite stored relative paths with the in-memory absolute ones.
        try
        {
            var dbAlbum = await albumRepository.GetAlbumByIdAsync(album.Id);
            if (dbAlbum is null)
            {
                return;
            }

            // DB tracks store filename only; match against the filename part of the absolute path.
            foreach (var (filePath, tags) in verified)
            {
                var fileName = Path.GetFileName(filePath);
                var dbTrack = dbAlbum.Tracks.FirstOrDefault(t => t.FilePath == fileName);
                if (dbTrack is null)
                {
                    continue;
                }

                dbTrack.Name = tags.TrackName;
                dbTrack.Index = tags.TrackIndex;
            }

            if (verified.Count == e.TrackUpdates.Count)
            {
                var anyVerified = verified.Values.First();
                dbAlbum.Name = anyVerified.AlbumName;
                dbAlbum.Artist = anyVerified.AlbumArtist;
                dbAlbum.Year = anyVerified.AlbumYear;
            }

            await albumRepository.AddOrUpdateAsync(dbAlbum);
            await unitOfWork.SaveChangesAsync();

            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist tag changes to database for album '{AlbumId}'", album.Id);
        }
    }

    public async Task WriteTagsFromSidecarsAsync(
        IReadOnlyList<(string AbsPath, string TrackName, Models.TrackSidecar? Sidecar)> tracks,
        Models.AlbumSidecar? albumSidecar,
        IProgress<(int Current, string TrackName)> progress,
        CancellationToken ct)
    {
        var albumName = albumSidecar?.ReleaseName;
        var albumArtist = albumSidecar?.ArtistName;
        uint albumYear = 0;
        if (albumSidecar?.ReleaseDate is { Length: >= 4 } dateStr)
        {
            uint.TryParse(dateStr[..4], out albumYear);
        }

        var albumGenres = albumSidecar?.Genres ?? [];

        var current = 0;
        foreach (var (absPath, trackName, sidecar) in tracks)
        {
            ct.ThrowIfCancellationRequested();

            if (sidecar is null || !System.IO.File.Exists(absPath))
            {
                if (sidecar is null)
                {
                    logger.LogDebug("Tag write skipped (no sidecar): '{FilePath}'", absPath);
                }
                else
                {
                    logger.LogWarning("Tag write skipped (file not found): '{FilePath}'", absPath);
                }

                current++;
                progress.Report((current, trackName));
                continue;
            }

            try
            {
                await Task.Run(() =>
                {
                    using var file = File.Create(absPath);
                    if (file is null)
                    {
                        return;
                    }

                    if (!string.IsNullOrEmpty(sidecar.Title))
                    {
                        file.Tag.Title = sidecar.Title;
                    }

                    if (sidecar.TrackNumber > 0)
                    {
                        file.Tag.Track = sidecar.TrackNumber;
                    }

                    if (sidecar.DiscNumber > 0)
                    {
                        file.Tag.Disc = sidecar.DiscNumber;
                    }

                    if (!string.IsNullOrEmpty(sidecar.MbRecordingId))
                    {
                        file.Tag.MusicBrainzTrackId = sidecar.MbRecordingId;
                    }

                    var genres = sidecar.Genres.Count > 0 ? sidecar.Genres : albumGenres;
                    if (genres.Count > 0)
                    {
                        file.Tag.Genres = [..genres];
                    }

                    if (!string.IsNullOrEmpty(albumName))
                    {
                        file.Tag.Album = albumName;
                    }

                    if (!string.IsNullOrEmpty(albumArtist))
                    {
                        file.Tag.AlbumArtists = [albumArtist];
                    }

                    if (albumYear > 0)
                    {
                        file.Tag.Year = albumYear;
                    }

                    file.Save();
                }, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to write tags to '{FilePath}'", absPath);
            }

            current++;
            progress.Report((current, trackName));
        }
    }
}