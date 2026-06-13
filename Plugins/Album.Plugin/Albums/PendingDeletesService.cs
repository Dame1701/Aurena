// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Album.Plugin.Artwork;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Albums;

internal interface IPendingDeletesService
{
    Task AddAsync(string path);
    Task ProcessAsync();
}

internal sealed class PendingDeletesService(ILogger<PendingDeletesService> logger) : IPendingDeletesService
{
    private static readonly string FilePath =
        Path.Combine(AurenaPaths.DataDirectory, "pending_deletes.json");

    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task AddAsync(string path)
    {
        await _lock.WaitAsync();
        try
        {
            var paths = await LoadAsync();
            if (!paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(path);
            }

            await SaveAsync(paths);
        }
        finally
        {
            _lock.Release();
        }

        await TryDeleteAsync(path);
    }

    public async Task ProcessAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var paths = await LoadAsync();
            var remaining = new List<string>();

            foreach (var path in paths)
            {
                if (!await TryDeleteAsync(path))
                {
                    remaining.Add(path);
                }
            }

            await SaveAsync(remaining);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<bool> TryDeleteAsync(string path)
    {
        if (!Directory.Exists(path))
        {
            return true;
        }

        try
        {
            await Task.Run(() => Directory.Delete(path, true));
            logger.LogInformation("Deleted old album folder: {Path}", path);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not delete old album folder (will retry later): {Path}", path);
            return false;
        }
    }

    private static async Task<List<string>> LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        try
        {
            await using var stream = File.OpenRead(FilePath);
            return await JsonSerializer.DeserializeAsync(stream, AlbumJsonContext.Default.ListString) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static async Task SaveAsync(List<string> paths)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, paths, AlbumJsonContext.Default.ListString);
    }
}