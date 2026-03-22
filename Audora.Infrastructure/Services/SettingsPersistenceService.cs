// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

public class SettingsPersistenceService
{
    private readonly ILogger<SettingsPersistenceService> _logger;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SettingsPersistenceService(IMemoryMessageBus messageBus, ILogger<SettingsPersistenceService> logger)
    {
        _logger = logger;
        _settingsPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");

        // Clean up any stale temp file left by a previous crash mid-write.
        var tempPath = _settingsPath + ".tmp";
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }

        messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChangedAsync);
    }

    private async Task OnCrossfadeSettingsChangedAsync(CrossfadeSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var crossfade = root["Crossfade"]?.AsObject() ?? new JsonObject();

            crossfade["Enabled"] = e.Enabled;
            crossfade["DurationSeconds"] = e.DurationSeconds;
            root["Crossfade"] = crossfade;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }
}