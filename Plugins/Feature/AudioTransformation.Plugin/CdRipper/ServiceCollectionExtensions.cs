// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
        // CD ripping is a Linux-only feature: LinuxDiscService (libc ioctl + cdparanoia) is the only disc
        // backend, and Windows/macOS have no equivalent wired up. Per the discovery model (CLAUDE.md), the
        // whole feature — its tab and its settings editor — is simply not contributed off Linux, so it never
        // appears rather than showing an empty "no drives" tab. The plugin's other halves (encode / export /
        // track-splitter) stay cross-platform; only this CD-specific slice is gated.
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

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