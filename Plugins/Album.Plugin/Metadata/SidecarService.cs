// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using Album.Plugin.Data.Models;
using Audora.Core;

namespace Album.Plugin.Metadata;

/// <summary>
/// Reads and writes track sidecar files. A sidecar is a small JSON file stored alongside
/// the audio file that holds MusicBrainz metadata and fingerprint results.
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
    /// Reads the sidecar for a track. Returns null if the file does not exist or cannot be parsed.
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
    /// Writes a baseline sidecar populated from the file's existing tags.
    /// Called when a track is first indexed and no sidecar exists yet.
    /// </summary>
    public Task WriteBaselineAsync(string trackFilePath, TrackTags tags)
    {
        return WriteAsync(trackFilePath, new TrackSidecar
        {
            MbRecordingId = tags.MbRecordingId,
            Title = tags.Title,
            Artist = tags.Artist,
            Album = tags.Album,
            Year = tags.Year,
            TrackNumber = tags.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Confidence = 0,
            FingerprintedAt = DateTimeOffset.UtcNow,
            Genres = [..tags.Genres]
        });
    }

    /// <summary>
    /// Writes a sidecar from a MusicBrainz identification result, merging with tag data
    /// where the tags are more reliable (e.g. album name, year, track number).
    /// </summary>
    public Task WriteFromRecordingAsync(
        string trackFilePath, MusicBrainzRecording recording, TrackTags tags)
    {
        return WriteAsync(trackFilePath, new TrackSidecar
        {
            MbRecordingId = recording.MbRecordingId,
            Title = recording.Title,
            Artist = recording.Artist,
            Album = !string.IsNullOrEmpty(tags.Album) ? tags.Album : recording.Album,
            Year = tags.Year > 0 ? tags.Year : recording.Year,
            TrackNumber = tags.TrackNumber > 0 ? tags.TrackNumber : (uint)recording.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Confidence = recording.Confidence,
            FingerprintedAt = DateTimeOffset.UtcNow,
            ReleaseCandidates = [..recording.ReleaseCandidates],
            Genres = [..recording.Genres]
        });
    }

    /// <summary>
    /// Reads a sidecar and converts it to a <see cref="MusicBrainzRecording"/>.
    /// Returns null if no sidecar exists or the sidecar has no MB recording ID.
    /// </summary>
    public async Task<MusicBrainzRecording?> ReadAsRecordingAsync(string trackFilePath)
    {
        var sidecar = await ReadAsync(trackFilePath);
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId))
        {
            return null;
        }

        var best = sidecar.ReleaseCandidates.Count > 0 ? sidecar.ReleaseCandidates[0] : null;
        var year = sidecar.Year > 0 ? sidecar.Year
            : best?.ReleaseDate is { Length: >= 4 } date && uint.TryParse(date[..4], out var y) ? y : 0;

        return new MusicBrainzRecording(
            sidecar.MbRecordingId, sidecar.Title, sidecar.Artist,
            sidecar.Album, year, (int)sidecar.TrackNumber,
            sidecar.Confidence, sidecar.ReleaseCandidates, sidecar.Genres);
    }

    /// <summary>
    /// Reads sidecars for all given track paths and returns genres aggregated by frequency —
    /// most common genre first. Used to populate the album-level genre list.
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
