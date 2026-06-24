// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Themes;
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

    // The bootstrap logger (Program.Main) has been flushed and replaced by the time this runs, so its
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
