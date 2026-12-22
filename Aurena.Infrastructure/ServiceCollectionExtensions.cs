// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Security;
using Aurena.Core.Services;
using Aurena.Infrastructure.MessageBus;
using Aurena.Infrastructure.Security;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Aurena.Infrastructure;

public static class ServiceCollectionExtensions
{
    private static void RegisterMessagingAndSettingsServices(IServiceCollection services)
    {
        services
            .AddSingleton<IMemoryMessageBus, MemoryMessageBus>()
            .AddSingleton<SettingsPersistenceService>()
            .AddSingleton<ISettingsPersistenceService>(sp => sp.GetRequiredService<SettingsPersistenceService>())
            .AddSingleton<IEqualiserPresetCatalog>(sp => new JsonEqualiserPresetCatalog(
                AurenaPaths.EqualiserPresetsFilePath,
                sp.GetRequiredService<ILogger<JsonEqualiserPresetCatalog>>()))
            .AddSingleton<IGenrePresetResolver, GenrePresetResolver>()
            .AddSingleton<IEmailService, SmtpEmailService>();

        // Secrets live in the OS credential store, never in the settings JSON. Under --testmode we swap
        // in an in-memory store so a dev box is never touched, mirroring the appliance-service fakes.
        services.AddSingleton<ISecretStore>(sp => sp.GetRequiredService<AppEnvironment>().IsTestMode
            ? new InMemorySecretStore()
            : OsSecretStore.Create(sp.GetRequiredService<ILogger<ISecretStore>>()));

        // The secret-side twin of SettingsPersistenceService: routes secret fields off change events
        // into the credential store. Like its settings sibling it must be force-resolved at startup so
        // its bus subscriptions are live (see App.axaml.cs).
        services
            .AddSingleton<SecretPersistenceService>()
            .AddSingleton<ISecretPersistenceService>(sp => sp.GetRequiredService<SecretPersistenceService>());
    }

    private static void RegisterConfiguredSettings(IServiceCollection services, IConfiguration configuration)
    {
        var mediaEngineSettings = configuration
            .GetSection(MediaEngineSettings.SectionName)
            .Get<MediaEngineSettings>() ?? new MediaEngineSettings();

        var crossfadeSettings = configuration
            .GetSection(CrossfadeSettings.SectionName)
            .Get<CrossfadeSettings>() ?? new CrossfadeSettings();

        var audioOutputSettings = configuration
            .GetSection(AudioOutputSettings.SectionName)
            .Get<AudioOutputSettings>() ?? new AudioOutputSettings();

        var themeSettings = configuration
            .GetSection(ThemeSettings.SectionName)
            .Get<ThemeSettings>() ?? new ThemeSettings();

        var vuMeterSettings = configuration
            .GetSection(VuMeterSettings.SectionName)
            .Get<VuMeterSettings>() ?? new VuMeterSettings();

        var audioMuseSettings = configuration
            .GetSection(AudioMuseSettings.SectionName)
            .Get<AudioMuseSettings>() ?? new AudioMuseSettings();

        var equaliserSettings = configuration
            .GetSection(EqualiserSettings.SectionName)
            .Get<EqualiserSettings>() ?? new EqualiserSettings();

        var loudnessSettings = configuration
            .GetSection(LoudnessSettings.SectionName)
            .Get<LoudnessSettings>() ?? new LoudnessSettings();

        var volumeSettings = configuration
            .GetSection(VolumeSettings.SectionName)
            .Get<VolumeSettings>() ?? new VolumeSettings();

        var playbackModeSettings = configuration
            .GetSection(PlaybackModeSettings.SectionName)
            .Get<PlaybackModeSettings>() ?? new PlaybackModeSettings();

        services.AddSingleton(mediaEngineSettings);
        services.AddSingleton(crossfadeSettings);
        services.AddSingleton(audioOutputSettings);
        services.AddSingleton(themeSettings);
        services.AddSingleton(vuMeterSettings);
        services.AddSingleton(audioMuseSettings);
        services.AddSingleton(equaliserSettings);
        services.AddSingleton(loudnessSettings);
        services.AddSingleton(volumeSettings);
        services.AddSingleton(playbackModeSettings);

        RegisterSmtpSettings(services, configuration);
    }

    // SMTP carries a secret (the password), so it's wired the secret-backed way rather than as a plain
    // snapshot: the singleton is hydrated from the credential store at resolve time (falling back to any
    // value still in config) and the password is routed to the store on change.
    private static void RegisterSmtpSettings(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(sp =>
        {
            var settings = configuration.GetSection(SmtpSettings.SectionName).Get<SmtpSettings>() ?? new SmtpSettings();
            settings.Password = sp.GetRequiredService<ISecretStore>().Get(SecretKeys.Smtp.Password) ?? settings.Password;
            return settings;
        });

        services.AddSecretPersistence<SmtpSettingsChangedEvent>(e => [(SecretKeys.Smtp.Password, e.Password)]);
    }

    // Attaches an OpenTelemetry listener + OTLP exporter to the message bus's ActivitySource, so a
    // whole publish→subscriber operation shows as a trace waterfall (e.g. in the local Aspire
    // Dashboard). Gated on the Tracing config toggle — off by default. When off nothing listens, so
    // the bus's StartActivity calls return null and tracing costs nothing. See docs/message-bus.md.
    private static void RegisterMessageBusTracing(IServiceCollection services, IConfiguration configuration)
    {
        var tracing = configuration.GetSection("Tracing");
        if (!tracing.GetValue<bool>("Enabled"))
        {
            return;
        }

        var endpoint = tracing.GetValue<string>("OtlpEndpoint");

        services.AddOpenTelemetry().WithTracing(builder =>
        {
            builder
                .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("Aurena"))
                .AddSource(MemoryMessageBus.ActivitySourceName)
                .AddOtlpExporter(options =>
                {
                    if (!string.IsNullOrWhiteSpace(endpoint))
                    {
                        options.Endpoint = new Uri(endpoint);
                    }
                });
        });
    }

    extension(IServiceCollection services)
    {
        public void AddServices(IConfiguration configuration)
        {
            RegisterMessagingAndSettingsServices(services);
            RegisterConfiguredSettings(services, configuration);
            RegisterMessageBusTracing(services, configuration);

            // The audio engine itself lives in Aurena.Audio; the host wires it via AddAudioEngine().
        }
    }
}