// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

public class SettingsPersistenceService
{
    private readonly ILogger<SettingsPersistenceService> _logger;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SettingsPersistenceService(IMemoryMessageBus messageBus, ILogger<SettingsPersistenceService> logger)
    {
        _logger = logger;
        _settingsPath = Path.Combine(AudoraPaths.DataDirectory, "appsettings.json");

        // Clean up any stale temp file left by a previous crash mid-write.
        var tempPath = _settingsPath + ".tmp";
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }

        messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<ThemeSettingsChangedEvent>(OnThemeSettingsChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<VuMeterSettingsChangedEvent>(OnVuMeterSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<SubsonicServerSettingsChangedEvent>(OnSubsonicSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<AudioMuseSettingsChangedEvent>(OnAudioMuseSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<RemoteApiSettingsChangedEvent>(OnRemoteApiSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<SmtpSettingsChangedEvent>(OnSmtpSettingsChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<JukeboxSettingsChangedEvent>(OnJukeboxSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<MediaScanSettingsChangedEvent>(OnMediaScanSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<RetroSettingsChangedEvent>(OnRetroSettingsChangedAsync)
            .BindToApplicationLifetime();
        messageBus.SubscribeAsync<SelectedPluginChangedEvent>(OnSelectedPluginChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<EditorPanelExpandedChangedEvent>(OnEditorPanelExpandedChangedAsync)
            .BindToApplicationLifetime();
    }

    private Task OnThemeSettingsChangedAsync(ThemeSettingsChangedEvent e)
    {
        return UpdateSettingAsync("Theme", theme =>
        {
            theme["Mode"] = e.Mode;
            theme["AccentSource"] = e.AccentSource;

            if (e.CustomAccentColour is not null)
            {
                theme["CustomAccentColour"] = e.CustomAccentColour;
            }
            else
            {
                theme.Remove("CustomAccentColour");
            }
        });
    }

    private Task OnVuMeterSettingsChangedAsync(VuMeterSettingsChangedEvent e)
    {
        return UpdateSettingAsync("VuMeter", vuMeter =>
        {
            vuMeter["PinkNoiseCorrection"] = e.PinkNoiseCorrection;
            vuMeter["ShowEqVuMeter"] = e.ShowEqVuMeter;
        });
    }

    private Task OnSubsonicSettingsChangedAsync(SubsonicServerSettingsChangedEvent e)
    {
        return UpdateSettingAsync("SubsonicServer", subSonic =>
        {
            subSonic["Enabled"] = e.Enabled;
            subSonic["Port"] = e.Port;
            subSonic["Username"] = e.Username;
            subSonic["Password"] = e.Password;
        });
    }

    private Task OnAudioMuseSettingsChangedAsync(AudioMuseSettingsChangedEvent e)
    {
        return UpdateSettingAsync("AudioMuse", audioMuse =>
        {
            audioMuse["Url"] = e.Url;
            audioMuse["ApiToken"] = e.ApiToken;
            audioMuse["AiProvider"] = e.AiProvider;
            audioMuse["AiModel"] = e.AiModel;
            audioMuse["OllamaServerUrl"] = e.OllamaServerUrl;
        });
    }

    private Task OnRemoteApiSettingsChangedAsync(RemoteApiSettingsChangedEvent e)
    {
        return UpdateSettingAsync("RemoteApi", remoteApi =>
        {
            remoteApi["Enabled"] = e.Enabled;
            remoteApi["Port"] = e.Port;
            remoteApi["HttpsEnabled"] = e.HttpsEnabled;
            if (e.CertificatePath is not null)
            {
                remoteApi["CertificatePath"] = e.CertificatePath;
            }
            else
            {
                remoteApi.Remove("CertificatePath");
            }

            if (e.CertificatePassword is not null)
            {
                remoteApi["CertificatePassword"] = e.CertificatePassword;
            }
            else
            {
                remoteApi.Remove("CertificatePassword");
            }
        });
    }

    private Task OnSmtpSettingsChangedAsync(SmtpSettingsChangedEvent e)
    {
        return UpdateSettingAsync("Smtp", smtp =>
        {
            smtp["Enabled"] = e.Enabled;
            smtp["Host"] = e.Host;
            smtp["Port"] = e.Port;
            smtp["Username"] = e.Username;
            smtp["Password"] = e.Password;
            smtp["FromName"] = e.FromName;
            smtp["FromAddress"] = e.FromAddress;
        });
    }

    private Task OnSelectedPluginChangedAsync(SelectedPluginChangedEvent e)
    {
        return UpdateSettingAsync("UI", ui => { ui["LastSelectedPluginTab"] = e.PluginName; });
    }

    private Task OnEditorPanelExpandedChangedAsync(EditorPanelExpandedChangedEvent e)
    {
        return UpdateSettingAsync("UI", ui => { ui["EditorPanelExpanded"] = e.IsExpanded; });
    }

    private Task OnCrossfadeSettingsChangedAsync(CrossfadeSettingsChangedEvent e)
    {
        return UpdateSettingAsync("Crossfade", crossfade =>
        {
            crossfade["Enabled"] = e.Enabled;
            crossfade["DurationSeconds"] = e.DurationSeconds;
        });
    }

    private Task OnJukeboxSettingsChangedAsync(JukeboxSettingsChangedEvent e)
    {
        return UpdateSettingAsync("Jukebox", jukebox =>
        {
            jukebox["CooldownEnabled"] = e.CooldownEnabled;
            jukebox["CooldownDurationSeconds"] = e.CooldownDurationSeconds;
        });
    }

    private Task OnMediaScanSettingsChangedAsync(MediaScanSettingsChangedEvent e)
    {
        return UpdateSettingAsync("AcoustId", acoustId =>
        {
            acoustId["ApiKey"] = e.ApiKey;
            acoustId["MinimumConfidence"] = e.MinimumConfidence;
        });
    }

    private Task OnRetroSettingsChangedAsync(RetroSettingsChangedEvent e)
    {
        return UpdateSettingAsync("Sid", sid =>
        {
            sid["CiaModel"] = e.CiaModel;
            sid["ClockSpeed"] = e.ClockSpeed;
            sid["ClockSpeedOption"] = e.ClockSpeedOption;
            sid["SidModel"] = e.SidModel;
            sid["SidModelOption"] = e.SidModelOption;
            sid["FilterEnabled"] = e.FilterEnabled;
            sid["DigiBoostEnabled"] = e.DigiBoostEnabled;
            sid["Mixer"] = e.Mixer;
            sid["HvscPath"] = e.HvscPath;
            sid["StilEnabled"] = e.StilEnabled;
            sid["BugListEnabled"] = e.BugListEnabled;
            sid["SongLengthEnabled"] = e.SongLengthEnabled;
        });
    }

    private async Task UpdateSettingAsync(string section, Action<JsonObject> mutate)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var sectionObj = root[section]?.AsObject() ?? new JsonObject();
            mutate(sectionObj);
            root[section] = sectionObj;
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