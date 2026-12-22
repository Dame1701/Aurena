// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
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
    Task<AlbumSidecar?> ReadAlbumAsync(string albumDirectoryPath);
    Task WriteAlbumAsync(string albumDirectoryPath, AlbumSidecar sidecar);

    Task WriteAlbumFromCandidateAsync(string albumDirectoryPath, ReleaseCandidate candidate,
        IReadOnlyList<string> genres);

    Task<IReadOnlyList<string>> AggregateGenresAsync(IReadOnlyList<string> trackFilePaths,
        CancellationToken ct = default);
}

internal class SidecarService(ILogger<SidecarService> logger) : ISidecarService
{
    public async Task<TrackSidecar?> ReadAsync(string trackFilePath)
    {
        var path = SidecarPaths.ForTrack(trackFilePath);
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

    public bool Exists(string trackFilePath) => File.Exists(SidecarPaths.ForTrack(trackFilePath));

    public async Task WriteAsync(string trackFilePath, TrackSidecar sidecar)
    {
        Directory.CreateDirectory(SidecarPaths.StoreIn(Path.GetDirectoryName(trackFilePath) ?? string.Empty));
        await WriteAtomicallyAsync(
            SidecarPaths.ForTrack(trackFilePath), sidecar, SidecarJsonContext.Default.TrackSidecar);
    }

    public async Task<AlbumSidecar?> ReadAlbumAsync(string albumDirectoryPath)
    {
        var path = SidecarPaths.ForAlbum(albumDirectoryPath);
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
        Directory.CreateDirectory(SidecarPaths.StoreIn(albumDirectoryPath));
        await WriteAtomicallyAsync(
            SidecarPaths.ForAlbum(albumDirectoryPath), sidecar, SidecarJsonContext.Default.AlbumSidecar);
    }

    // The sidecar is the authoritative store, so a crash mid-write must not leave it truncated: write the
    // whole document beside it, then swap it in. A killed process leaves a stray .tmp, never a partial sidecar.
    private static async Task WriteAtomicallyAsync<T>(
        string path, T sidecar, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        var temporaryPath = $"{path}.tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(stream, sidecar, typeInfo);
        }

        File.Move(temporaryPath, path, overwrite: true);
    }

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
}
