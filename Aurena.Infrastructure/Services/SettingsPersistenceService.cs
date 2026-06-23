// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using Aurena.Core;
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

        Register<CrossfadeSettingsChangedEvent>("Crossfade", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["DurationSeconds"] = e.DurationSeconds;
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

        Register<VuMeterSettingsChangedEvent>("VuMeter", (e, s) =>
        {
            s["PinkNoiseCorrection"] = e.PinkNoiseCorrection;
            s["ShowEqVuMeter"] = e.ShowEqVuMeter;
        });

        Register<SubsonicServerSettingsChangedEvent>("SubsonicServer", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Port"] = e.Port;
            s["Username"] = e.Username;
            s["Password"] = e.Password;
            s["ApiKey"] = e.ApiKey;
        });

        Register<AudioMuseSettingsChangedEvent>("AudioMuse", (e, s) =>
        {
            s["Url"] = e.Url;
            s["ApiToken"] = e.ApiToken;
            s["AiProvider"] = e.AiProvider;
            s["AiModel"] = e.AiModel;
            s["OllamaServerUrl"] = e.OllamaServerUrl;
        });

        Register<RemoteApiSettingsChangedEvent>("RemoteApi", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Port"] = e.Port;
            s["HttpsEnabled"] = e.HttpsEnabled;
            if (e.CertificatePath is not null)
            {
                s["CertificatePath"] = e.CertificatePath;
            }
            else
            {
                s.Remove("CertificatePath");
            }

            if (e.CertificatePassword is not null)
            {
                s["CertificatePassword"] = e.CertificatePassword;
            }
            else
            {
                s.Remove("CertificatePassword");
            }
        });

        Register<SmtpSettingsChangedEvent>("Smtp", (e, s) =>
        {
            s["Enabled"] = e.Enabled;
            s["Host"] = e.Host;
            s["Port"] = e.Port;
            s["Username"] = e.Username;
            s["Password"] = e.Password;
            s["FromName"] = e.FromName;
            s["FromAddress"] = e.FromAddress;
        });

        Register<EqualizerSettingsChangedEvent>("Equalizer", (e, s) =>
        {
            s["Bypassed"] = e.Bypassed;
            s["Mode"] = e.Mode.ToString();
            s["AutoStrategy"] = e.AutoStrategy.ToString();
            if (e.SelectedPresetName is not null)
            {
                s["SelectedPresetName"] = e.SelectedPresetName;
            }
            else
            {
                s.Remove("SelectedPresetName");
            }

            var gains = new JsonArray();
            foreach (var gain in e.ManualGains)
            {
                gains.Add(JsonValue.Create(gain));
            }

            s["ManualGains"] = gains;
        });

        Register<SelectedPluginChangedEvent>("Shell", (e, s) => s["LastSelectedPluginTab"] = e.PluginName);
        Register<SelectedEditorChangedEvent>("Shell", (e, s) => s["LastSelectedEditorTab"] = e.EditorName);
        Register<EditorPanelExpandedChangedEvent>("Shell", (e, s) => s["EditorPanelExpanded"] = e.IsExpanded);

        foreach (var contributor in contributors)
        {
            contributor.Configure(this);
        }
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
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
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