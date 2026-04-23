// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;

namespace Jukebox.Plugin.Configuration;

public class JukeboxSettings
{
    private static readonly string FilePath =
        Path.Combine(AppContext.BaseDirectory, "audora-jukebox-settings.json");

    public bool CooldownEnabled { get; set; } = true;
    public int CooldownDurationSeconds { get; set; } = 30;

    public static JukeboxSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                return JsonSerializer.Deserialize<JukeboxSettings>(json) ?? new JukeboxSettings();
            }
        }
        catch
        {
        }

        return new JukeboxSettings();
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch
        {
        }
    }
}