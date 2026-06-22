// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Infrastructure.MessageBus;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure;

public static class ServiceCollectionExtensions
{
    private static void RegisterMessagingAndSettingsServices(IServiceCollection services)
    {
        services
            .AddSingleton<IMemoryMessageBus, MemoryMessageBus>()
            .AddSingleton<SettingsPersistenceService>()
            .AddSingleton<ISettingsPersistenceService>(sp => sp.GetRequiredService<SettingsPersistenceService>())
            .AddSingleton<IEqualizerPresetCatalog, JsonEqualizerPresetCatalog>()
            .AddSingleton<IGenrePresetResolver, GenrePresetResolver>()
            .AddSingleton<IEmailService, SmtpEmailService>();
    }

    private static void RegisterConfiguredSettings(IServiceCollection services, IConfiguration configuration)
    {
        var mediaEngineSettings = configuration
            .GetSection(MediaEngineSettings.SectionName)
            .Get<MediaEngineSettings>() ?? new MediaEngineSettings();

        var crossfadeSettings = configuration
            .GetSection(CrossfadeSettings.SectionName)
            .Get<CrossfadeSettings>() ?? new CrossfadeSettings();

        var themeSettings = configuration
            .GetSection(ThemeSettings.SectionName)
            .Get<ThemeSettings>() ?? new ThemeSettings();

        var vuMeterSettings = configuration
            .GetSection(VuMeterSettings.SectionName)
            .Get<VuMeterSettings>() ?? new VuMeterSettings();

        var subsonicSettings = configuration
            .GetSection(SubsonicSettings.SectionName)
            .Get<SubsonicSettings>() ?? new SubsonicSettings();

        var audioMuseSettings = configuration
            .GetSection(AudioMuseSettings.SectionName)
            .Get<AudioMuseSettings>() ?? new AudioMuseSettings();

        var smtpSettings = configuration
            .GetSection(SmtpSettings.SectionName)
            .Get<SmtpSettings>() ?? new SmtpSettings();

        var equalizerSettings = configuration
            .GetSection(EqualizerSettings.SectionName)
            .Get<EqualizerSettings>() ?? new EqualizerSettings();

        services.AddSingleton(mediaEngineSettings);
        services.AddSingleton(crossfadeSettings);
        services.AddSingleton(themeSettings);
        services.AddSingleton(vuMeterSettings);
        services.AddSingleton(subsonicSettings);
        services.AddSingleton(audioMuseSettings);
        services.AddSingleton(smtpSettings);
        services.AddSingleton(equalizerSettings);
    }

    extension(IServiceCollection services)
    {
        public void AddServices(IConfiguration configuration)
        {
            RegisterMessagingAndSettingsServices(services);
            RegisterConfiguredSettings(services, configuration);

            // The audio engine itself lives in Aurena.Audio; the host wires it via AddAudioEngine().
        }
    }
}
