// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using Album.Plugin.Data.Models;
using Audora.Core;

namespace Album.Plugin.Metadata;

/// <summary>
///     Reads and writes track sidecar files. A sidecar is a small JSON file stored alongside
///     the audio file that holds MusicBrainz metadata and fingerprint results.
/// </summary>
public class SidecarService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    // -------------------------------------------------------------------------
    // Core read / write
    // -------------------------------------------------------------------------

    /// <summary>Returns the sidecar file path for a given audio file.</summary>
    public string GetSidecarPath(string trackFilePath)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        var filename = Path.GetFileName(trackFilePath);
        return Path.Combine(dir, FileTypes.MetadataStoreName, $"{filename}.json");
    }

    /// <summary>
    ///     Reads the sidecar for a track. Returns null if the file does not exist or cannot be parsed.
    /// </summary>
    public async Task<TrackSidecar?> ReadAsync(string trackFilePath)
    {
        var path = GetSidecarPath(trackFilePath);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<TrackSidecar>(stream, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Writes a sidecar for a track, creating the metadata directory if needed.</summary>
    public async Task WriteAsync(string trackFilePath, TrackSidecar sidecar)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        Directory.CreateDirectory(Path.Combine(dir, FileTypes.MetadataStoreName));
        var path = GetSidecarPath(trackFilePath);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, sidecar, JsonOptions);
    }

    // -------------------------------------------------------------------------
    // Higher-level helpers
    // -------------------------------------------------------------------------

    /// <summary>
    ///     Writes a baseline sidecar populated from the file's existing tags.
    ///     Called when a track is first indexed and no sidecar exists yet.
    /// </summary>
    public Task WriteBaselineAsync(string trackFilePath, TrackTags tags)
    {
        return WriteAsync(trackFilePath, new TrackSidecar
        {
            MbRecordingId = tags.MbRecordingId,
            Title = tags.Title,
            TrackNumber = tags.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Genres = [..tags.Genres]
        });
    }

    /// <summary>
    ///     Reads a sidecar and converts it to a <see cref="MusicBrainzRecording" />.
    ///     Returns null if no sidecar exists or the sidecar has no MB recording ID.
    /// </summary>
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

    // -------------------------------------------------------------------------
    // Album sidecar
    // -------------------------------------------------------------------------

    /// <summary>Returns the album sidecar path for a given album directory.</summary>
    public string GetAlbumSidecarPath(string albumDirectoryPath)
    {
        return Path.Combine(albumDirectoryPath, FileTypes.MetadataStoreName, "album.json");
    }

    /// <summary>
    ///     Reads the album sidecar for a directory. Returns null if the file does not exist or cannot be parsed.
    /// </summary>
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
            return await JsonSerializer.DeserializeAsync<AlbumSidecar>(stream, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Writes an album sidecar, creating the metadata directory if needed.</summary>
    public async Task WriteAlbumAsync(string albumDirectoryPath, AlbumSidecar sidecar)
    {
        Directory.CreateDirectory(Path.Combine(albumDirectoryPath, FileTypes.MetadataStoreName));
        var path = GetAlbumSidecarPath(albumDirectoryPath);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, sidecar, JsonOptions);
    }

    /// <summary>
    ///     Writes a baseline album sidecar from file tags.
    ///     Called when a directory is first scanned and no album sidecar exists yet.
    /// </summary>
    public Task WriteAlbumBaselineAsync(string albumDirectoryPath, TrackTags tags)
    {
        return WriteAlbumAsync(albumDirectoryPath, new AlbumSidecar
        {
            ReleaseName = tags.Album,
            ArtistName = tags.Artist,
            ReleaseDate = tags.Year > 0 ? tags.Year.ToString() : string.Empty,
            OriginalReleaseDate = tags.Year > 0 ? tags.Year.ToString() : string.Empty,
            Genres = [..tags.Genres]
        });
    }

    /// <summary>
    ///     Writes an album sidecar from a MusicBrainz release candidate.
    /// </summary>
    public Task WriteAlbumFromCandidateAsync(string albumDirectoryPath, ReleaseCandidate candidate,
        IReadOnlyList<string> genres)
    {
        return WriteAlbumAsync(albumDirectoryPath, new AlbumSidecar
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
    }

    // -------------------------------------------------------------------------
    // Aggregation helpers
    // -------------------------------------------------------------------------

    /// <summary>
    ///     Reads sidecars for all given track paths and returns genres aggregated by frequency —
    ///     most common genre first. Used to populate the album-level genre list.
    /// </summary>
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