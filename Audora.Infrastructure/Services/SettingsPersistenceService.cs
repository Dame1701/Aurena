// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Audora.Core.Events;
using Audora.Core.MessageBus;

namespace Audora.Infrastructure.Services;

public class SettingsPersistenceService
{
    private readonly string _settingsPath;

    public SettingsPersistenceService(IMemoryMessageBus messageBus)
    {
        _settingsPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
        messageBus.Subscribe<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChanged);
    }

    private void OnCrossfadeSettingsChanged(CrossfadeSettingsChangedEvent e)
    {
        try
        {
            var json     = File.ReadAllText(_settingsPath);
            var root     = JsonNode.Parse(json)!.AsObject();
            var crossfade = root["Crossfade"]?.AsObject() ?? new JsonObject();

            crossfade["Enabled"]         = e.Enabled;
            crossfade["DurationSeconds"] = e.DurationSeconds;
            root["Crossfade"]            = crossfade;

            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(_settingsPath, root.ToJsonString(options));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SettingsPersistenceService] Failed to save settings: {ex.Message}");
        }
    }
}
