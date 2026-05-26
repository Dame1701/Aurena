// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

public class SettingsPersistenceService : ISettingsPersistenceService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly ILogger<SettingsPersistenceService> _logger;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly List<object> _handlerRoots = [];

    public SettingsPersistenceService(
        IMemoryMessageBus messageBus,
        ILogger<SettingsPersistenceService> logger,
        IEnumerable<ISettingsPersistenceContributor> contributors)
    {
        _messageBus = messageBus;
        _logger = logger;
        _settingsPath = Path.Combine(AudoraPaths.DataDirectory, "appsettings.json");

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

        Register<SelectedPluginChangedEvent>("Shell", (e, s) => s["LastSelectedPluginTab"] = e.PluginName);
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
        _messageBus.SubscribeAsync<TEvent>(handler).BindToApplicationLifetime();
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
