// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using System.Text.Json.Nodes;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Services;

public class SettingsPersistenceService : ISettingsPersistenceService
{
    private readonly List<object> _handlerRoots = [];
    private readonly ILogger<SettingsPersistenceService> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SettingsPersistenceService(
        IMemoryMessageBus messageBus,
        ILogger<SettingsPersistenceService> logger,
        IEnumerable<ISettingsPersistenceContributor> contributors)
        : this(messageBus, logger, contributors, AurenaPaths.SettingsFilePath)
    {
    }

    // The settings-path overload exists so tests can point at a temp file instead of the real
    // appsettings.json. DI uses the public constructor above.
    internal SettingsPersistenceService(
        IMemoryMessageBus messageBus,
        ILogger<SettingsPersistenceService> logger,
        IEnumerable<ISettingsPersistenceContributor> contributors,
        string settingsPath)
    {
        _messageBus = messageBus;
        _logger = logger;
        _settingsPath = settingsPath;

        var tempPath = _settingsPath + ".tmp";
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }

        RegisterBuiltInMappings(this);

        foreach (var contributor in contributors)
        {
            contributor.Configure(this);
        }
    }


    /// <summary>
    ///     The host-owned sections' mappings, registered against <paramref name="target" />. Separate from the
    ///     constructor so a test can drive them through <c>SettingsPersistenceProbe</c> exactly as it drives a
    ///     plugin's contributed ones — otherwise these, the built-ins, would be the only mappings in the app
    ///     reachable solely by standing up the real service over a real file.
    /// </summary>
    internal static void RegisterBuiltInMappings(ISettingsPersistenceService target)
    {
        void Register<TEvent>(string section, Action<TEvent, JsonObject> mutate) where TEvent : AppEvent
            => target.Register(section, mutate);

        Register<CrossfadeSettingsChangedEvent>("Crossfade", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["DurationSeconds"] = e.DurationSeconds;
        });

        Register<AudioOutputSettingsChangedEvent>(AudioOutputSettings.SectionName, (e, s) =>
        {
            s["OutputRate"] = e.OutputRate;
            s["TakesExclusiveControl"] = e.TakesExclusiveControl;
        });

        // Written into the same section, but by the coordinator rather than the editor: it records what the
        // device's volume was before Aurena moved it, so a run that dies without restoring can be undone by
        // the next one. Removed rather than zeroed once given back — the key's absence is "nothing held",
        // and a stored 0 would be a level to restore.
        Register<DeviceVolumeRestorePointChangedEvent>(AudioOutputSettings.SectionName, (e, s) =>
        {
            if (e.LevelBeforeAurena is { } level)
            {
                s["DeviceVolumeBeforeAurena"] = level;
            }
            else
            {
                s.Remove("DeviceVolumeBeforeAurena");
            }
        });

        Register<ThemeSettingsChangedEvent>("Theme", (e, s) =>
        {
            s["Mode"] = e.Mode;
            s["AccentSource"] = e.AccentSource;
            if (e.CustomAccentColour is not null)
            {
                s["CustomAccentColour"] = e.CustomAccentColour;
            }
            else
            {
                s.Remove("CustomAccentColour");
            }
        });

        Register<SkinSettingsChangedEvent>("Theme", (e, s) =>
        {
            if (e.SkinName is not null)
            {
                s["SkinName"] = e.SkinName;
            }
            else
            {
                s.Remove("SkinName");
            }
        });

        Register<UiScaleSettingsChangedEvent>("Theme", (e, s) =>
        {
            if (e.UiScale is { } scale)
            {
                s["UiScale"] = scale;
            }
            else
            {
                s.Remove("UiScale");
            }
        });

        Register<VuBarPitchChangedEvent>("Theme", (e, s) =>
        {
            if (e.VuBarPitch is { } pitch)
            {
                s["VuBarPitch"] = pitch;
            }
            else
            {
                s.Remove("VuBarPitch");
            }
        });

        Register<VolumeChangedEvent>("Volume", (e, s) =>
        {
            // Only Aurena's own level is remembered. Under bit-perfect output the fader moves the device's
            // instead, and that level belongs to the machine — writing it here would overwrite the user's
            // setting with a number that was never theirs, and hand it back next launch as if it were.
            if (e.Source is not AudioVolumeSource.App)
            {
                return;
            }

            s["Level"] = e.Volume;
            s["IsMuted"] = e.IsMuted;
        });

        Register<PlaybackModeChangedEvent>("PlaybackMode", (e, s) =>
        {
            s["Shuffle"] = e.Shuffle;
            s["Loop"] = e.Loop.ToString();
        });

        Register<VuMeterSettingsChangedEvent>("VuMeter", (e, s) =>
        {
            s["PinkNoiseCorrection"] = e.PinkNoiseCorrection;
            s["ShowEqVuMeter"] = e.ShowEqVuMeter;
        });

        Register<AudioMuseSettingsChangedEvent>("AudioMuse", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Url"] = e.Url;
            s["ApiToken"] = e.ApiToken;
            s["AiProvider"] = e.AiProvider;
            s["AiModel"] = e.AiModel;
            s["OllamaServerUrl"] = e.OllamaServerUrl;
        });

        Register<SmtpSettingsChangedEvent>("Smtp", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Host"] = e.Host;
            s["Port"] = e.Port;
            s["Username"] = e.Username;
            // Password is a secret: it goes to the OS credential store via SecretPersistenceService, never
            // into this JSON. See SecretRegistrationExtensions / SecretKeys.Smtp.Password.
            //
            // Removed rather than merely skipped. Builds before the credential store wrote it here in
            // plaintext, and this section is mutated in place (UpdateSettingAsync loads it from disk), so
            // not writing the key leaves the old value sitting there for good — readable, and outliving
            // the migration that was supposed to move it somewhere safe.
            s.Remove("Password");
            s["FromName"] = e.FromName;
            s["FromAddress"] = e.FromAddress;
        });

        Register<EqualiserSettingsChangedEvent>("Equalizer", (e, s) =>
        {
            s["Bypassed"] = e.Bypassed;
            s["Mode"] = e.Mode.ToString();
            s["AutoStrategy"] = e.AutoStrategy.ToString();
            // Drop the legacy singular key written by earlier builds so it can't shadow the list.
            s.Remove("SelectedPresetName");
            if (e.SelectedPresetNames.Length > 0)
            {
                var names = new JsonArray();
                foreach (var name in e.SelectedPresetNames)
                {
                    names.Add(JsonValue.Create(name));
                }

                s["SelectedPresetNames"] = names;
            }
            else
            {
                s.Remove("SelectedPresetNames");
            }

            var gains = new JsonArray();
            foreach (var gain in e.ManualGains)
            {
                gains.Add(JsonValue.Create(gain));
            }

            s["ManualGains"] = gains;
        });

        Register<LoudnessSettingsChangedEvent>("Loudness", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Mode"] = e.Mode.ToString();
            s["PreAmpDb"] = e.PreAmpDb;
            s["PreventClipping"] = e.PreventClipping;
            s["FallbackGainDb"] = e.FallbackGainDb;
        });

        Register<RecentSearchesChangedEvent>("Shell", (e, s) =>
        {
            var terms = new JsonArray();
            foreach (var term in e.Terms)
            {
                terms.Add(JsonValue.Create(term));
            }

            s["RecentSearches"] = terms;
        });

        Register<SelectedPluginChangedEvent>("Shell", (e, s) => s["LastSelectedPluginTab"] = e.PluginName);
        Register<SelectedEditorChangedEvent>("Shell", (e, s) => s["LastSelectedEditorTab"] = e.EditorName);
        Register<EditorPanelExpandedChangedEvent>("Shell", (e, s) => s["EditorPanelExpanded"] = e.IsExpanded);
    }

    public void Register<TEvent>(string section, Action<TEvent, JsonObject> mutate) where TEvent : AppEvent
    {
        Func<TEvent, Task> handler = e => UpdateSettingAsync(section, obj => mutate(e, obj));
        _handlerRoots.Add(handler);
        _messageBus.SubscribeAsync(handler);
    }

    private async Task UpdateSettingAsync(string section, Action<JsonObject> mutate)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();

            var parts = section.Split(':');
            var parent = root;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var existing = parent[parts[i]]?.AsObject() ?? new JsonObject();
                parent[parts[i]] = existing;
                parent = existing;
            }

            var sectionObj = parent[parts[^1]]?.AsObject() ?? new JsonObject();
            mutate(sectionObj);
            parent[parts[^1]] = sectionObj;
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath,
                root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save {Section} settings", section);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}