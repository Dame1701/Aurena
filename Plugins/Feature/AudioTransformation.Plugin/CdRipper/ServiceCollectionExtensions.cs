// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.CdRipper;

internal static class ServiceCollectionExtensions
{
    public static void AddCdRipperServices(this IServiceCollection services)
    {
        services.AddPluginSettings<CdRipperSettings>(CdRipperSettings.SectionName);
        services.AddSettingsPersistence<CdRipperSettingsChangedEvent>(CdRipperSettings.SectionName, (e, s) =>
        {
            s["Device"] = e.Device;
            s["ParanoiaMode"] = e.ParanoiaMode.ToString();
        });

        services.AddHttpClient<IDiscService, LinuxDiscService>(client =>
        {
            // MusicBrainz requires an informative User-Agent
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Aurena/1.0 (github.com/AurenaMusic/Aurena)");
        });

        // Share MusicBrainz's 1 req/sec budget with every other caller (e.g. Album metadata/artwork).
        services.AddRateLimiter(WellKnownRateLimits.MusicBrainz);

        services
            .AddSingleton<RipperPluginViewModel>(sp => new RipperPluginViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<IEncodingProfileService>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IEnumerable<IEncodingFormatDescriptor>>(),
                sp.GetRequiredService<IDispatcher>()))
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RipperPluginViewModel>());

        services.AddSingleton<CdRipperSettingsEditorViewModel>(sp =>
            new CdRipperSettingsEditorViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IMemoryMessageBus>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<CdRipperSettingsEditorViewModel>());
    }
}
