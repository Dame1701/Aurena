// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using Album.Plugin.Data.Models;
using Audora.Core;

namespace Album.Plugin.Services.Scan;

public static class TrackSidecarStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string GetSidecarPath(string trackFilePath)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        var filename = Path.GetFileName(trackFilePath);
        return Path.Combine(dir, FileTypes.MetadataStoreName, $"{filename}.json");
    }

    public static async Task<TrackSidecar?> ReadAsync(string trackFilePath)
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

    public static async Task WriteAsync(string trackFilePath, TrackSidecar sidecar)
    {
        var dir = Path.GetDirectoryName(trackFilePath) ?? string.Empty;
        Directory.CreateDirectory(Path.Combine(dir, FileTypes.MetadataStoreName));
        var path = GetSidecarPath(trackFilePath);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, sidecar, JsonOptions);
    }
}