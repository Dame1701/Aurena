// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;
using File = TagLib.File;

namespace Album.Plugin.MediaScan;

internal interface IAlbumTagWriter
{
    Task SaveTagsAsync(SaveTrackTagsRequestedEvent e, IAlbumRepository albumRepository);
}

internal sealed class AlbumTagWriter(IMemoryMessageBus messageBus, ILogger<AlbumTagWriter> logger) : IAlbumTagWriter
{
    public async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e, IAlbumRepository albumRepository)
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

            messageBus.Publish(new AlbumUpdatedEvent(album));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist tag changes to database for album '{AlbumId}'", album.Id);
        }
    }
}