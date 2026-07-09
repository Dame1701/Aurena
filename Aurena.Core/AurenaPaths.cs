// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core;

public static class AurenaPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aurena");

    public static string DatabasePath { get; } =
        Path.Combine(DataDirectory, "aurena-datastore.db");

    // User-editable settings, kept in the shared data folder alongside the database. On first launch
    // it is seeded from the default shipped next to the executable (see App startup).
    public static string SettingsFilePath { get; } =
        Path.Combine(DataDirectory, "appsettings.json");

    // User-editable EQ preset catalog, kept alongside the database. Seeded from the built-in defaults
    // on first launch (see JsonEqualizerPresetCatalog) so users can add presets and edit genre aliases.
    public static string EqualizerPresetsFilePath { get; } =
        Path.Combine(DataDirectory, "equalizer-presets.json");

    // Persistent on-disk search indexes (one subdirectory per Lucene index) so they survive a
    // restart and need not be rebuilt from the whole library on every launch.
    public static string SearchIndexDirectory { get; } =
        Path.Combine(DataDirectory, "search");

    // User skin packs (.skin JSON), kept in the shared data folder. Seeded with the bundled example
    // skins on first launch (see App startup).
    public static string SkinsDirectory { get; } =
        Path.Combine(DataDirectory, "skins");

    public static string LogDirectory { get; } =
        Path.Combine(DataDirectory, "logs");

    // Captures failures that happen before the configured logger exists (it is built from
    // appsettings.json, so a settings load failure has no other sink). Retired once the real
    // logger is up — see App startup.
    public static string BootstrapLogFilePath { get; } =
        Path.Combine(LogDirectory, "bootstrap.log");
}