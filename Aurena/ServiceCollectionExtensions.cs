// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Appliance;
using Aurena.Core.Remote;
using Aurena.Hosts.Scan;
using Aurena.Themes;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services, bool testMode = false)
    {
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
        services.AddSingleton<IAccentColourService, AppAccentColourService>();
        services.AddSingleton<IAccentColorResolver, AppAccentColorResolver>();
        services.AddSingleton<IPowerService, SystemctlPowerService>();
        services.AddSingleton<IDisplayService, KscreenDisplayService>();

        if (testMode)
        {
            services.AddSingleton<IWifiService, FakeWifiService>();
            services.AddSingleton<FakeAudioStack>();
            services.AddSingleton<IAudioOutputService>(sp => sp.GetRequiredService<FakeAudioStack>());
            services.AddSingleton<IBluetoothService>(sp => sp.GetRequiredService<FakeAudioStack>());
        }
        else
        {
            services.AddSingleton<IWifiService, NmcliWifiService>();
            services.AddSingleton<IAudioOutputService, PactlAudioOutputService>();
            services.AddSingleton<IBluetoothService, BluetoothService>();
        }
    }

    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<PlaybackWarningViewModel>();
        services.AddSingleton<VuMeterViewModel>();
        services.AddSingleton<EditorsHostViewModel>();
        services.AddSingleton<MediaPluginsHostViewModel>();
        services.AddSingleton<WifiSettingsViewModel>();
        services.AddSingleton<AudioOutputViewModel>();
        services.AddSingleton<ApplianceControlsViewModel>();

        // The unified Scan tab: a host-owned MediaPluginViewModel (so it appears as a top-level tab)
        // that drives every plugin's scan through one shared directory walk.
        services.AddSingleton<MediaScanCoordinator>();
        services.AddSingleton<ScanHubViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<ScanHubViewModel>());
    }
}