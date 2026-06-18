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

internal sealed class PendingDeletesService(string queueFilePath, ILogger<PendingDeletesService> logger)
    : IPendingDeletesService
{
    // The on-disk retry queue. Injected (the live location is wired in DI) so tests can drive a
    // throwaway file instead of the user's real data directory.
    private readonly string _filePath = queueFilePath;

    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task AddAsync(string path)
    {
        // Delete straight away; only persist the path for a later retry if that fails (e.g. a file is
        // still locked). A path that was deleted successfully must NEVER linger in the queue: ProcessAsync
        // later deletes everything still in it, so a stale "already deleted" entry would silently destroy
        // whatever comes to occupy that same path — e.g. after the album is renamed back to its old
        // folder. That is real data loss, so success has to remove the entry rather than leave it.
        if (await TryDeleteAsync(path))
        {
            await RemoveFromQueueAsync(path);
            return;
        }

        await _lock.WaitAsync();
        try
        {
            var paths = await LoadAsync();
            if (!paths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(path);
                await SaveAsync(paths);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task RemoveFromQueueAsync(string path)
    {
        await _lock.WaitAsync();
        try
        {
            var paths = await LoadAsync();
            if (paths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                await SaveAsync(paths);
            }
        }
        finally
        {
            _lock.Release();
        }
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

    private async Task<List<string>> LoadAsync()
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer.DeserializeAsync(stream, AlbumJsonContext.Default.ListString) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private async Task SaveAsync(List<string> paths)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await using var stream = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(stream, paths, AlbumJsonContext.Default.ListString);
    }
}