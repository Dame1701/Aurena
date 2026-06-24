// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using Aurena.UI.Icons;
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Appliance;

// One Wi-Fi network row in the kiosk Wi-Fi panel. The toggle action connects (or prompts for a
// password) when disconnected and disconnects when this is the active network; saved networks expose a
// Forget action. Toggle/Forget call back into WifiSettingsViewModel.
internal sealed class WifiNetworkViewModel : ReactiveObject
{
    public WifiNetworkViewModel(
        WifiNetwork network,
        Func<WifiNetworkViewModel, Task> toggle,
        Func<WifiNetworkViewModel, Task> forget)
    {
        Ssid = network.Ssid;
        Signal = network.Signal;
        Secured = network.Secured;
        IsActive = network.IsActive;
        IsSaved = network.IsSaved;

        ToggleCommand = ReactiveCommand.CreateFromTask(() => toggle(this));
        ForgetCommand = ReactiveCommand.CreateFromTask(() => forget(this));
    }

    public string Ssid { get; }
    public int Signal { get; }
    public bool Secured { get; }
    public bool IsActive { get; }
    public bool IsSaved { get; }

    public IconDescriptor SignalIcon => Signal switch
    {
        >= 75 => PackIconPhosphorIconsKind.WifiHigh,
        >= 50 => PackIconPhosphorIconsKind.WifiHigh,
        >= 25 => PackIconPhosphorIconsKind.WifiMedium,
        > 0 => PackIconPhosphorIconsKind.WifiLow,
        _ => PackIconPhosphorIconsKind.WifiSlash
    };

    public IconDescriptor LockIcon => PackIconPhosphorIconsKind.Lock;

    // Connected rows offer disconnect (plug-off); all others offer connect (plug).
    public IconDescriptor ToggleIcon => IsActive ? PackIconPhosphorIconsKind.PlugsConnected : PackIconPhosphorIconsKind.Plugs;

    public ReactiveCommand<Unit, Unit> ToggleCommand { get; }
    public ReactiveCommand<Unit, Unit> ForgetCommand { get; }
}