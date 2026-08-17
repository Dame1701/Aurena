// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core;

public static class AurenaPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aurena");

    public static string DatabasePath { get; } =
        Path.Combine(DataDirectory, "aurena-datastore.db");

    // Timestamped database snapshots created by the backup service, kept alongside the live database so a
    // backup and a restore never leave the data folder unless the user explicitly exports one.
    public static string BackupsDirectory { get; } =
        Path.Combine(DataDirectory, "backups");

    // Where network media-pool shares are mounted — one directory per pool, created on demand by the share
    // mounter. Kept under the data folder so the app owns and can clean up its own mount points.
    public static string MountsDirectory { get; } =
        Path.Combine(DataDirectory, "mounts");

    // A restore that the user has chosen but not yet applied: the picked file is copied here and swapped
    // over DatabasePath on the next launch, before any DbContext opens (see DatabaseRestore). Sits next to
    // the database (same volume) so the final swap is an atomic move, not a cross-device copy.
    public static string PendingRestorePath { get; } =
        Path.Combine(DataDirectory, "aurena-datastore.pending-restore.db");

    // User-editable settings, kept in the shared data folder alongside the database. On first launch
    // it is seeded from the default shipped next to the executable (see App startup).
    public static string SettingsFilePath { get; } =
        Path.Combine(DataDirectory, "appsettings.json");

    // User-editable EQ preset catalog, kept alongside the database. Seeded from the built-in defaults
    // on first launch (see JsonEqualiserPresetCatalog) so users can add presets and edit genre aliases.
    public static string EqualiserPresetsFilePath { get; } =
        Path.Combine(DataDirectory, "equalizer-presets.json");

    // Persistent on-disk search indexes (one subdirectory per Lucene index) so they survive a
    // restart and need not be rebuilt from the whole library on every launch.
    public static string SearchIndexDirectory { get; } =
        Path.Combine(DataDirectory, "search");

    // User skin packs (.skin JSON), kept in the shared data folder. Seeded with the bundled example
    // skins on first launch (see App startup).
    public static string SkinsDirectory { get; } =
        Path.Combine(DataDirectory, "skins");

    // Last-resort secret storage for a Linux session with no keyring behind org.freedesktop.secrets
    // (a headless box, a container). Unencrypted, so the store that writes here says so loudly and only
    // after the Secret Service has been tried — see PlaintextSecretStore.
    public static string SecretsDirectory { get; } =
        Path.Combine(DataDirectory, "secrets");

    public static string LogDirectory { get; } =
        Path.Combine(DataDirectory, "logs");

    // Captures failures that happen before the configured logger exists (it is built from
    // appsettings.json, so a settings load failure has no other sink). Retired once the real
    // logger is up — see App startup.
    public static string BootstrapLogFilePath { get; } =
        Path.Combine(LogDirectory, "bootstrap.log");
}