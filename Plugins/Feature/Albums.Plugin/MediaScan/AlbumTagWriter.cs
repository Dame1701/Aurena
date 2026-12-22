// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;
using File = TagLib.File;

namespace Albums.Plugin.MediaScan;

internal interface ISidecarTagWriter
{
    Task WriteTagsFromSidecarsAsync(
        IReadOnlyList<(string AbsPath, string TrackName, TrackSidecar? Sidecar)> tracks,
        AlbumSidecar? albumSidecar,
        IProgress<(int Current, string TrackName)> progress,
        CancellationToken ct);
}

internal sealed class AlbumTagWriter(ILogger<AlbumTagWriter> logger) : ISidecarTagWriter
{
    public async Task WriteTagsFromSidecarsAsync(
        IReadOnlyList<(string AbsPath, string TrackName, TrackSidecar? Sidecar)> tracks,
        AlbumSidecar? albumSidecar,
        IProgress<(int Current, string TrackName)> progress,
        CancellationToken ct)
    {
        var albumName = albumSidecar?.ReleaseName;
        var albumArtist = albumSidecar?.ArtistName;
        var albumYear = AlbumSidecarYear.Of(albumSidecar);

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