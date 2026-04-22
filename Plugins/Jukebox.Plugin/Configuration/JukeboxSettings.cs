// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
                return System.Text.Json.JsonSerializer.Deserialize<JukeboxSettings>(json) ?? new JukeboxSettings();
            }
        }
        catch { }
        return new JukeboxSettings();
    }

    public void Save()
    {
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch { }
    }
}
