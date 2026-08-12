// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

        // Disc reading is platform-specific: only Linux has an implementation (libc ioctl + cdparanoia).
        // Elsewhere the seam stays non-null and simply reports no drives, so no caller branches on platform.
        if (OperatingSystem.IsLinux())
        {
            services.AddHttpClient<IDiscService, LinuxDiscService>(client =>
            {
                // MusicBrainz requires an informative User-Agent
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Aurena/1.0 (github.com/AurenaMusic/Aurena)");
            });

            // Share MusicBrainz's 1 req/sec budget with every other caller (e.g. Album metadata/artwork).
            services.AddRateLimiter(WellKnownRateLimits.MusicBrainz);
        }
        else
        {
            services.AddSingleton<IDiscService, NullDiscService>();
        }

        services
            .AddSingleton<ICdRipSubmissionService, CdRipSubmissionService>()
            .AddSingleton<RipperPluginViewModel>(sp => new RipperPluginViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<ICdRipSubmissionService>(),
                sp.GetRequiredService<IWorkflowEngine>(),
                sp.GetRequiredService<IEncodingProfileService>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IDispatcher>(),
                sp.GetRequiredService<ILogger<RipperPluginViewModel>>()))
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RipperPluginViewModel>());

        services.AddSingleton<CdRipperSettingsEditorViewModel>(sp =>
            new CdRipperSettingsEditorViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IMemoryMessageBus>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<CdRipperSettingsEditorViewModel>());
    }
}