// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using Albums.Plugin.Data.Models;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Metadata;

internal interface ISidecarService
{
    Task<TrackSidecar?> ReadAsync(string trackFilePath);

    /// <summary>
    ///     Whether this track has a sidecar on disk, without reading or parsing it. A cheap probe for the
    ///     scan's unchanged-file fast path, which must not skip a file whose sidecar has gone missing.
    /// </summary>
    bool Exists(string trackFilePath);
    Task WriteAsync(string trackFilePath, TrackSidecar sidecar);
    Task WriteBaselineAsync(string trackFilePath, TrackTags tags);
    Task<MusicBrainzRecording?> ReadAsRecordingAsync(string trackFilePath);
    Task<AlbumSidecar?> ReadAlbumAsync(string albumDirectoryPath);
    Task WriteAlbumAsync(string albumDirectoryPath, AlbumSidecar sidecar);
    Task WriteAlbumBaselineAsync(string albumDirectoryPath, TrackTags tags);

    Task WriteAlbumFromCandidateAsync(string albumDirectoryPath, ReleaseCandidate candidate,
        IReadOnlyList<string> genres);

    Task<IReadOnlyList<string>> AggregateGenresAsync(IReadOnlyList<string> trackFilePaths,
        CancellationToken ct = default);
}

internal class SidecarService(ILogger<SidecarService> logger) : ISidecarService
{
    public async Task<TrackSidecar?> ReadAsync(string trackFilePath)
    {
        var path = GetTrackSidecarPath(trackFilePath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync(stream, SidecarJsonContext.Default.TrackSidecar);
        }
        catch (Exception ex)
        {
            // A corrupt sidecar is the source of truth silently going missing — surface it rather
            // than letting the track fall back to DB-derived metadata with no trace.
            logger.LogWarning(ex, "Failed to read track sidecar {Path}; treating as absent", path);
            return null;
        }
    }

    public bool Exists(string trackFilePath) => File.Exists(GetTrackSidecarPath(trackFilePath));

    public async Task WriteAsync(string trackFilePath, TrackSidecar sidecar)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        Directory.CreateDirectory(Path.Combine(dir, FileTypes.MetadataStoreName));
        var path = GetTrackSidecarPath(trackFilePath);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, sidecar, SidecarJsonContext.Default.TrackSidecar);
    }

    public Task WriteBaselineAsync(string trackFilePath, TrackTags tags)
        => WriteAsync(trackFilePath, new TrackSidecar
        {
            MbRecordingId = tags.MbRecordingId,
            Title = tags.Title,
            TrackNumber = tags.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Genres = [..tags.Genres]
        });

    public async Task<MusicBrainzRecording?> ReadAsRecordingAsync(string trackFilePath)
    {
        var sidecar = await ReadAsync(trackFilePath);
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId))
        {
            return null;
        }

        return new MusicBrainzRecording(
            sidecar.MbRecordingId, sidecar.Title, string.Empty,
            string.Empty, 0, (int)sidecar.TrackNumber,
            sidecar.Confidence, [], sidecar.Genres);
    }

    public async Task<AlbumSidecar?> ReadAlbumAsync(string albumDirectoryPath)
    {
        var path = GetAlbumSidecarPath(albumDirectoryPath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync(stream, SidecarJsonContext.Default.AlbumSidecar);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to read album sidecar {Path}; treating as absent", path);
            return null;
        }
    }

    public async Task WriteAlbumAsync(string albumDirectoryPath, AlbumSidecar sidecar)
    {
        Directory.CreateDirectory(Path.Combine(albumDirectoryPath, FileTypes.MetadataStoreName));
        var path = GetAlbumSidecarPath(albumDirectoryPath);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, sidecar, SidecarJsonContext.Default.AlbumSidecar);
    }

    public Task WriteAlbumBaselineAsync(string albumDirectoryPath, TrackTags tags)
        => WriteAlbumAsync(albumDirectoryPath, new AlbumSidecar
        {
            ReleaseName = tags.Album,
            ArtistName = tags.Artist,
            ReleaseDate = tags.Year > 0 ? tags.Year.ToString() : string.Empty,
            OriginalReleaseDate = tags.Year > 0 ? tags.Year.ToString() : string.Empty,
            Genres = [..tags.Genres]
        });

    public Task WriteAlbumFromCandidateAsync(
        string albumDirectoryPath, ReleaseCandidate candidate, IReadOnlyList<string> genres)
        => WriteAlbumAsync(albumDirectoryPath, new AlbumSidecar
        {
            MbReleaseGroupId = candidate.MbReleaseGroupId,
            MbReleaseId = candidate.MbReleaseId,
            ReleaseName = candidate.ReleaseName,
            ArtistName = candidate.ArtistName,
            ReleaseDate = candidate.ReleaseDate,
            OriginalReleaseDate = candidate.ReleaseGroupFirstReleaseDate,
            TotalTracks = candidate.TotalTracks,
            Genres = [..genres]
        });

    public async Task<IReadOnlyList<string>> AggregateGenresAsync(
        IReadOnlyList<string> trackFilePaths, CancellationToken ct = default)
    {
        var all = new List<string>();

        foreach (var path in trackFilePaths)
        {
            ct.ThrowIfCancellationRequested();
            var sidecar = await ReadAsync(path);
            if (sidecar is not null)
            {
                all.AddRange(sidecar.Genres);
            }
        }

        return all
            .GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();
    }

    private string GetAlbumSidecarPath(string albumDirectoryPath)
        => Path.Combine(albumDirectoryPath, FileTypes.MetadataStoreName, "album.json");

    private string GetTrackSidecarPath(string trackFilePath)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        var filename = Path.GetFileName(trackFilePath);

        return Path.Combine(dir, FileTypes.MetadataStoreName, $"{filename}.json");
    }
}