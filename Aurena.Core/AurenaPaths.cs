// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    // Where the shipped read-only payload lives — the Plugins tree and the bundled example skins.
    // Beside the executable everywhere except inside a macOS .app, where it is Contents/Resources.
    //
    // The bundle is not a style choice. codesign treats every file under Contents/MacOS as nested
    // code, so a payload directory there cannot be sealed: the plugin folders are named
    // "<Name>.Plugin", which codesign reads as a plugin bundle and rejects for having no Info.plist,
    // and the whole-bundle seal fails with it. An app that ships with a failed seal is reported by
    // Gatekeeper as *damaged* rather than merely unsigned, which costs the user a terminal command
    // instead of a right-click → Open. Staging the payload in Contents/Resources lets it be sealed
    // as resources, which is what it is. See Aurena.Mac/macOS/seal-app.sh.
    public static string BundledPayloadDirectory { get; } =
        ResolveBundledPayloadDirectory(AppContext.BaseDirectory, Directory.Exists);

    // The pure half, so the layout rule is testable without a bundle to run inside.
    internal static string ResolveBundledPayloadDirectory(
        string baseDirectory, Func<string, bool> directoryExists)
    {
        // Only ever true on macOS: the check is for the real bundle layout, not the host OS, so a
        // path that merely contains the segment names on another platform is left alone.
        if (Path.DirectorySeparatorChar != '/')
        {
            return baseDirectory;
        }

        var executables = Path.TrimEndingDirectorySeparator(baseDirectory);
        if (!executables.EndsWith("/Contents/MacOS", StringComparison.Ordinal))
        {
            return baseDirectory;
        }

        var resources = Path.Combine(Path.GetDirectoryName(executables)!, "Resources");

        // A bundle built before the payload moved still has to start, so an absent Resources
        // directory falls back to the old layout rather than losing every plugin to a dead path.
        return directoryExists(resources) ? resources : baseDirectory;
    }
}