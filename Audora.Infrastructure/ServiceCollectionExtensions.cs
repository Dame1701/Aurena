// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.MessageBus;
using Audora.Core.Serializers;
using Audora.Core.Services;
using Audora.Infrastructure.Data;
using Audora.Infrastructure.MessageBus;
using Audora.Infrastructure.Repository;
using Audora.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Infrastructure;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public void AddInfrastructure()
        {
            services
                .AddSingleton(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                })
                .AddHttpClient()
                .AddDbContext<AudoraContext>()
                .AddUnitOfWork<AudoraContext>()
                .AddScoped<IMediaPoolRepository, MediaPoolRepository>()
                .AddSingleton<IMediaPoolService, MediaPoolService>()
                .AddSingleton<IRatingService, RatingService>()
                .AddSingleton<AudoraDbInitializer>()
                .AddHostedService<AudoraDbInitializer>(sp => sp.GetRequiredService<AudoraDbInitializer>());
        }

        public void AddServices(IConfiguration configuration)
        {
            RegisterMessagingAndSettingsServices(services);
            RegisterConfiguredSettings(services, configuration);

            // The audio engine itself lives in Audora.Audio; the host wires it via AddAudioEngine().
        }
    }

    private static void RegisterMessagingAndSettingsServices(IServiceCollection services)
    {
        services
            .AddSingleton<IMemoryMessageBus, WeakMemoryMessageBus>()
            .AddSingleton<IMessageSerializer<byte[]>, MessagePackSerializer>()
            .AddSingleton<SettingsPersistenceService>()
            .AddSingleton<ISettingsPersistenceService>(sp => sp.GetRequiredService<SettingsPersistenceService>())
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

        services.AddSingleton(mediaEngineSettings);
        services.AddSingleton(crossfadeSettings);
        services.AddSingleton(themeSettings);
        services.AddSingleton(vuMeterSettings);
        services.AddSingleton(subsonicSettings);
        services.AddSingleton(audioMuseSettings);
        services.AddSingleton(smtpSettings);
    }
}