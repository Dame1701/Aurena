// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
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
        _settingsPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");

        // Clean up any stale temp file left by a previous crash mid-write.
        var tempPath = _settingsPath + ".tmp";
        if (File.Exists(tempPath))
        {
            File.Delete(tempPath);
        }

        _ = messageBus.SubscribeAsync<CrossfadeSettingsChangedEvent>(OnCrossfadeSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<ThemeSettingsChangedEvent>(OnThemeSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<VuMeterSettingsChangedEvent>(OnVuMeterSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<SubsonicServerSettingsChangedEvent>(OnSubsonicSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<AudioMuseSettingsChangedEvent>(OnAudioMuseSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<RemoteApiSettingsChangedEvent>(OnRemoteApiSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<SmtpSettingsChangedEvent>(OnSmtpSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<SelectedPluginChangedEvent>(OnSelectedPluginChangedAsync);
    }

    private async Task OnThemeSettingsChangedAsync(ThemeSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var theme = root["Theme"]?.AsObject() ?? new JsonObject();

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

            root["Theme"] = theme;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save theme settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnVuMeterSettingsChangedAsync(VuMeterSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var vuMeter = root["VuMeter"]?.AsObject() ?? new JsonObject();

            vuMeter["PinkNoiseCorrection"] = e.PinkNoiseCorrection;
            vuMeter["ShowEqVuMeter"] = e.ShowEqVuMeter;
            root["VuMeter"] = vuMeter;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save VU meter settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnSubsonicSettingsChangedAsync(SubsonicServerSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var subsonic = root["SubsonicServer"]?.AsObject() ?? new JsonObject();

            subsonic["Enabled"] = e.Enabled;
            subsonic["Port"] = e.Port;
            subsonic["Username"] = e.Username;
            subsonic["Password"] = e.Password;
            root["SubsonicServer"] = subsonic;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save Subsonic server settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnAudioMuseSettingsChangedAsync(AudioMuseSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var audioMuse = root["AudioMuse"]?.AsObject() ?? new JsonObject();

            audioMuse["Url"] = e.Url;
            audioMuse["ApiToken"] = e.ApiToken;
            audioMuse["AiProvider"] = e.AiProvider;
            audioMuse["AiModel"] = e.AiModel;
            audioMuse["OllamaServerUrl"] = e.OllamaServerUrl;
            root["AudioMuse"] = audioMuse;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save AudioMuse settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnRemoteApiSettingsChangedAsync(RemoteApiSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var remoteApi = root["RemoteApi"]?.AsObject() ?? new JsonObject();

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

            root["RemoteApi"] = remoteApi;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save Remote API settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnSmtpSettingsChangedAsync(SmtpSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var smtp = root["Smtp"]?.AsObject() ?? new JsonObject();

            smtp["Enabled"] = e.Enabled;
            smtp["Host"] = e.Host;
            smtp["Port"] = e.Port;
            smtp["Username"] = e.Username;
            smtp["Password"] = e.Password;
            smtp["FromName"] = e.FromName;
            smtp["FromAddress"] = e.FromAddress;
            root["Smtp"] = smtp;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save SMTP settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnSelectedPluginChangedAsync(SelectedPluginChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var ui = root["UI"]?.AsObject() ?? new JsonObject();
            ui["LastSelectedPlugin"] = e.PluginName;
            root["UI"] = ui;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save selected plugin");
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task OnCrossfadeSettingsChangedAsync(CrossfadeSettingsChangedEvent e)
    {
        await _writeLock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_settingsPath);
            var root = JsonNode.Parse(json)!.AsObject();
            var crossfade = root["Crossfade"]?.AsObject() ?? new JsonObject();

            crossfade["Enabled"] = e.Enabled;
            crossfade["DurationSeconds"] = e.DurationSeconds;
            root["Crossfade"] = crossfade;

            var options = new JsonSerializerOptions { WriteIndented = true };
            var tempPath = _settingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, root.ToJsonString(options));
            File.Move(tempPath, _settingsPath, true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save settings");
        }
        finally
        {
            _writeLock.Release();
        }
    }
}