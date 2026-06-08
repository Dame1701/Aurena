// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Appliance;
using Audora.Core.Remote;
using Audora.FileManager;
using Audora.Themes;
using Audora.UI.Common;
using Audora.UI.Editors;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Audora;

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
            services.AddSingleton<IBluetoothService, BluetoothctlService>();
        }
    }

    public static void AddViewModels(this IServiceCollection services)
    {
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        services.AddSingleton<VuMeterViewModel>();
        services.AddSingleton<EditorsHostViewModel>();
        services.AddSingleton<MediaPluginsHostViewModel>();
        services.AddSingleton<WifiSettingsViewModel>();
        services.AddSingleton<AudioOutputViewModel>();
        services.AddSingleton<ApplianceControlsViewModel>();
        services.AddFileManagerServices();
    }
}