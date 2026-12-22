// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace Kiosk.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddKioskControls(this IServiceCollection services)
    {
        // Power is always the real service — it only ever runs on user action (and the overlay that
        // triggers it is kiosk-only), so there's no dev-box hardware to fake.
        services.AddSingleton<IPowerService, SystemctlPowerService>();

        // Wi-Fi / audio / Bluetooth / display touch real hardware (or kscreen-doctor), so --testmode swaps
        // them for in-memory fakes to exercise the controls on a dev box. The choice is made per-resolution
        // from AppEnvironment rather than at registration so the plugin owns it without the host handing
        // flags into RegisterServices.
        services.AddSingleton<FakeAudioStack>();
        services.AddSingleton<IWifiService>(sp => sp.GetRequiredService<AppEnvironment>().IsTestMode
            ? new FakeWifiService()
            : ActivatorUtilities.CreateInstance<NmcliWifiService>(sp));
        services.AddSingleton<IAudioOutputService>(sp => sp.GetRequiredService<AppEnvironment>().IsTestMode
            ? sp.GetRequiredService<FakeAudioStack>()
            : ActivatorUtilities.CreateInstance<PactlAudioOutputService>(sp));
        services.AddSingleton<IBluetoothService>(sp => sp.GetRequiredService<AppEnvironment>().IsTestMode
            ? sp.GetRequiredService<FakeAudioStack>()
            : ActivatorUtilities.CreateInstance<BluetoothService>(sp));
        services.AddSingleton<IDisplayService>(sp => sp.GetRequiredService<AppEnvironment>().IsTestMode
            ? new FakeDisplayService()
            : ActivatorUtilities.CreateInstance<KscreenDisplayService>(sp));

        services.AddSingleton<WifiSettingsViewModel>();
        services.AddSingleton<AudioOutputViewModel>();
        services.AddSingleton<KioskControlsViewModel>();
        services.AddSingleton<IShellOverlay>(sp => sp.GetRequiredService<KioskControlsViewModel>());
        // Also expose the same VM as the host's optional system-menu trigger, so the chrome-bar gear
        // button opens this menu. Dropping the plugin removes the trigger from the host bar automatically.
        services.AddSingleton<IShellSystemMenu>(sp => sp.GetRequiredService<KioskControlsViewModel>());

        services.AddHostedService<KioskBootService>();
    }
}