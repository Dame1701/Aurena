// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Configuration;
using Avalonia;
using Avalonia.Styling;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Aurena;

// The synchronous pre-DI bootstrap that has to run before the splash appears: load settings, build
// the configured logger, apply the persisted theme. Kept separate from App so App is just wiring.
internal static class StartupBootstrap
{
    // The shared data folder is the source of truth for appsettings.json (user-editable, next to the
    // database). It is absent on first launch, so seed it from the default shipped alongside the
    // executable before reading it (the file is required).
    public static IConfigurationRoot LoadConfiguration()
    {
        var defaultSettings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        try
        {
            if (!File.Exists(AurenaPaths.SettingsFilePath) && File.Exists(defaultSettings))
            {
                File.Copy(defaultSettings, AurenaPaths.SettingsFilePath);
            }

            MigrateEditorTabOrderDividers(AurenaPaths.SettingsFilePath, defaultSettings);

            return new ConfigurationBuilder()
                .SetBasePath(AurenaPaths.DataDirectory)
                .AddJsonFile("appsettings.json", false, true)
                // Env vars override the JSON file, so a single launch can disable a server without
                // touching the shared appsettings (e.g. Subsonic.Plugin__Enabled=false for a debug run
                // alongside another instance that already owns the port).
                .AddEnvironmentVariables()
                .Build();
        }
        catch (Exception ex)
        {
            // Still on the bootstrap logger (the configured logger is built from this very file), so
            // this lands in bootstrap.log. Both paths are machine-specific, resolved at runtime.
            Log.Fatal(ex,
                "Could not load settings from '{SettingsPath}'. Copy '{DefaultSettings}' to "
                + "'{SettingsPath}', then relaunch Aurena.",
                AurenaPaths.SettingsFilePath, defaultSettings);
            Log.CloseAndFlush();
            throw;
        }
    }

    // The bottom editor strip gained '|' divider markers in Shell:EditorTabOrder after the strip first shipped,
    // so a settings file seeded from an older build carries none and renders its icons as one un-split cluster.
    // Nothing writes this key back at runtime, so such a file would never pick up the grouped layout on its own.
    // This one-time migration rewrites the stored value from the freshly shipped default when — and only when —
    // the stored value predates the markers. A targeted text replace keeps the file's formatting and comments
    // intact (rather than round-tripping the whole JSON). Best-effort: any failure leaves the still-valid old
    // value in place.
    private static void MigrateEditorTabOrderDividers(string settingsPath, string defaultSettingsPath)
    {
        try
        {
            if (!File.Exists(settingsPath) || !File.Exists(defaultSettingsPath))
            {
                return;
            }

            var currentOrder = ReadEditorTabOrder(settingsPath);
            var defaultOrder = ReadEditorTabOrder(defaultSettingsPath);
            if (MigrateEditorTabOrderValue(currentOrder, defaultOrder) is not { } migratedOrder)
            {
                return;
            }

            var text = File.ReadAllText(settingsPath);
            var updated = text.Replace($"\"{currentOrder}\"", $"\"{migratedOrder}\"", StringComparison.Ordinal);
            if (!string.Equals(updated, text, StringComparison.Ordinal))
            {
                File.WriteAllText(settingsPath, updated);
                Log.Information("Migrated Shell:EditorTabOrder to the divider-aware default layout.");
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not migrate Shell:EditorTabOrder dividers in '{SettingsPath}'", settingsPath);
        }
    }

    // The value to migrate a stored Shell:EditorTabOrder to, or null when it needs no change: a stored value
    // that already carries '|' markers (a current or hand-marked file), a default with no markers to adopt, a
    // missing value, or one already equal to the default are all left untouched.
    internal static string? MigrateEditorTabOrderValue(string? currentOrder, string? defaultOrder)
    {
        if (currentOrder is null || defaultOrder is null
                                 || currentOrder.Contains('|') || !defaultOrder.Contains('|')
                                 || string.Equals(currentOrder, defaultOrder, StringComparison.Ordinal))
        {
            return null;
        }

        return defaultOrder;
    }

    private static string? ReadEditorTabOrder(string settingsPath)
    {
        using var stream = File.OpenRead(settingsPath);
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        return document.RootElement.TryGetProperty("Shell", out var shell)
               && shell.TryGetProperty("EditorTabOrder", out var order)
               && order.ValueKind == JsonValueKind.String
            ? order.GetString()
            : null;
    }

    // Copies the bundled example skins shipped next to the executable into the user's skins folder. Each
    // skin is a self-contained folder (manifest + assets), copied whole and skipped if it already exists so
    // a user's edits are never overwritten. Best-effort: a failure just means the built-in skins aren't
    // offered, which is harmless.
    public static void SeedBundledSkins()
    {
        var source = Path.Combine(AurenaPaths.BundledPayloadDirectory, "Skins", "Bundled");
        if (!Directory.Exists(source))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(AurenaPaths.SkinsDirectory);
            foreach (var skinFolder in Directory.EnumerateDirectories(source))
            {
                var destination = Path.Combine(AurenaPaths.SkinsDirectory, Path.GetFileName(skinFolder));
                if (!Directory.Exists(destination))
                {
                    CopyDirectory(skinFolder, destination);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not seed bundled skins from '{Source}'", source);
        }
    }

    // Force-restores the built-in skins to their shipped state: deletes each bundled skin's installed copy and
    // re-copies it from the app bundle, repairing any edits or breakage. User-authored skins in the folder are
    // left untouched (only the folders that ship in the bundle are replaced). Returns the restored skin names;
    // best-effort per skin, so a single failure doesn't abort the rest.
    public static IReadOnlyList<string> ResetBundledSkins()
    {
        var source = Path.Combine(AurenaPaths.BundledPayloadDirectory, "Skins", "Bundled");
        if (!Directory.Exists(source))
        {
            return [];
        }

        Directory.CreateDirectory(AurenaPaths.SkinsDirectory);
        var restored = new List<string>();
        foreach (var skinFolder in Directory.EnumerateDirectories(source))
        {
            var name = Path.GetFileName(skinFolder);
            var destination = Path.Combine(AurenaPaths.SkinsDirectory, name);
            try
            {
                if (Directory.Exists(destination))
                {
                    Directory.Delete(destination, true);
                }

                CopyDirectory(skinFolder, destination);
                restored.Add(name);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not reset bundled skin '{Skin}'", name);
            }
        }

        return restored;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (var subDirectory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(subDirectory, Path.Combine(destination, Path.GetFileName(subDirectory)));
        }
    }

    public static Logger BuildSerilogLogger(IConfiguration configuration)
    {
        var logConfig = new LoggerConfiguration();

        // Map existing Logging:LogLevel entries to Serilog levels
        var defaultLevel = configuration.GetValue("Logging:LogLevel:Default", "Debug");
        logConfig.MinimumLevel.Is(ToSerilogLevel(defaultLevel));

        foreach (var entry in configuration.GetSection("Logging:LogLevel").GetChildren()
                     .Where(c => c.Key != "Default" && c.Value is not null))
        {
            logConfig.MinimumLevel.Override(entry.Key, ToSerilogLevel(entry.Value!));
        }

        logConfig.WriteTo.Debug();

        // Conditionally add file sink
        var fileSection = configuration.GetSection("FileLogging");
        if (fileSection.GetValue<bool>("Enabled"))
        {
            var path = fileSection["Path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(AurenaPaths.LogDirectory, "aurena-.log");
            }

            var rollingInterval = fileSection.GetValue("RollingInterval", RollingInterval.Day);
            var retainedCount = fileSection.GetValue("RetainedFileCountLimit", 7);

            logConfig.WriteTo.File(
                path,
                rollingInterval: rollingInterval,
                retainedFileCountLimit: retainedCount,
                buffered: false); // flush each line immediately so logs survive a hard crash

            // Write to debug output immediately so the path is visible before the
            // global logger is fully wired up, and after so it appears in the file too.
            var resolvedPath = path.Replace("-.log", $"-{DateTime.Now:yyyyMMdd}.log");
            Debug.WriteLine($"[Aurena] File logging enabled → {resolvedPath}");
        }

        return logConfig.CreateLogger();
    }

    // The bootstrap logger (AurenaHost.Run) has been flushed and replaced by the time this runs, so its
    // file handle is released and the file can go. Best-effort: a leftover bootstrap.log is harmless.
    public static void TryDeleteBootstrapLog()
    {
        try
        {
            if (File.Exists(AurenaPaths.BootstrapLogFilePath))
            {
                File.Delete(AurenaPaths.BootstrapLogFilePath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // Mirrors ThemesEditorViewModel.ApplyThemeVariant — kept here for the pre-splash apply so the
    // saved Mode ("System"/"Light"/"Dark") maps to the same variant the editor would later restore.
    public static void ApplyPersistedThemeVariant(Application app, IConfiguration configuration)
    {
        var themeSettings = configuration.GetSection(ThemeSettings.SectionName).Get<ThemeSettings>()
                            ?? new ThemeSettings();

        app.RequestedThemeVariant = themeSettings.Mode switch
        {
            "Light" => ThemeVariant.Light,
            "System" => ThemeVariant.Default,
            _ => ThemeVariant.Dark
        };
    }

    private static LogEventLevel ToSerilogLevel(string melLevel)
    {
        return melLevel switch
        {
            "Trace" => LogEventLevel.Verbose,
            "Information" => LogEventLevel.Information,
            "Warning" => LogEventLevel.Warning,
            "Error" => LogEventLevel.Error,
            "Critical" => LogEventLevel.Fatal,
            "None" => LogEventLevel.Fatal,
            _ => LogEventLevel.Debug
        };
    }
}