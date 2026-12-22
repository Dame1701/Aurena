// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aurena.OsIntegration;

internal static class OsIntegrationServiceCollectionExtensions
{
    /// <summary>
    ///     Wires the OS-integration seams: the now-playing surface, the sleep hold, the two coordinators
    ///     that drive them from the bus, and the settings section that switches them on.
    ///     <para>
    ///         Both back-ends are supplied by the platform head, separately, because they are different
    ///         questions and a platform can gain one without the other. Whatever the head leaves out falls back
    ///         to the null arm.
    ///     </para>
    /// </summary>
    public static IServiceCollection AddOsIntegration(this IServiceCollection services)
    {
        services.AddPluginSettings<OsIntegrationSettings>(OsIntegrationSettings.SectionName);
        services.AddSettingsPersistence<OsIntegrationSettingsChangedEvent>(
            OsIntegrationSettings.SectionName,
            (e, s) =>
            {
                s["ShowNowPlaying"] = e.ShowNowPlaying;
                s["RespondToMediaKeys"] = e.RespondToMediaKeys;
                s["PreventSleep"] = e.PreventSleep;
            });

        // The platform head registered its own back-ends before this ran (PlatformIntegration.RegisterServices);
        // TryAdd leaves those alone and fills in only what the head did not supply, so a platform without a
        // back-end reports no capability and the settings section says so rather than offering switches that
        // do nothing.
        services.TryAddSingleton<INowPlayingBridge, NullNowPlayingBridge>();
        services.TryAddSingleton<ISleepInhibitor, NullSleepInhibitor>();

        // Bus subscribers that only work by subscribing, so nothing else pulls them in — eagerly activated
        // at start-up (App.axaml.cs) and handed back in the shutdown sequence.
        services.AddSingleton<NowPlayingCoordinator>();
        services.AddSingleton<SleepInhibitCoordinator>();

        services.AddSingleton<OsIntegrationSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<OsIntegrationSettingsViewModel>());

        return services;
    }

    /// <summary>
    ///     Eagerly resolves the two coordinators, which do their work purely by subscribing to the bus.
    ///     Keeps them internal to their own folder rather than exposing them just to be activated; mirrors
    ///     <c>ActivateAudioServices</c>.
    /// </summary>
    public static void ActivateOsIntegration(this IServiceProvider services)
    {
        _ = services.GetRequiredService<NowPlayingCoordinator>();
        _ = services.GetRequiredService<SleepInhibitCoordinator>();
    }

    /// <summary>
    ///     Gives the operating system back what Aurena took from it: the now-playing surface (and with it
    ///     any claim on the media keys) and the sleep hold.
    ///     <para>
    ///         Synchronous and non-blocking on every platform — clearing an info centre and releasing a bus
    ///         name are both fire-and-forget — so unlike the audio device this adds no measurable time to a
    ///         quit, and no second settle poll. Does nothing if start-up never activated them.
    ///     </para>
    /// </summary>
    public static void ReleaseOsIntegrationSurfaces(this IServiceProvider services)
    {
        // These are singletons, so this hands back the live ones start-up activated — the pair actually
        // holding the surface. Resolving would *construct* them if nothing had, claiming a surface only to
        // give it straight back, which is why the caller skips this step entirely when start-up never
        // finished (the same reasoning as ReleaseAudioDevicesAsync).
        services.GetRequiredService<NowPlayingCoordinator>().ShutDown();
        services.GetRequiredService<SleepInhibitCoordinator>().ShutDown();
    }
}
