// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Audora.Appliance;

// One Wi-Fi network row in the kiosk Wi-Fi panel. The toggle action connects (or prompts for a
// password) when disconnected and disconnects when this is the active network; saved networks expose a
// Forget action. Toggle/Forget call back into WifiSettingsViewModel.
public sealed class WifiNetworkViewModel : ReactiveObject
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
        >= 75 => MaterialIconKind.WifiStrength4,
        >= 50 => MaterialIconKind.WifiStrength3,
        >= 25 => MaterialIconKind.WifiStrength2,
        > 0 => MaterialIconKind.WifiStrength1,
        _ => MaterialIconKind.WifiStrengthOutline
    };

    public IconDescriptor LockIcon => MaterialIconKind.Lock;

    // Connected rows offer disconnect (plug-off); all others offer connect (plug).
    public IconDescriptor ToggleIcon => IsActive ? MaterialIconKind.PowerPlugOff : MaterialIconKind.PowerPlug;

    public ReactiveCommand<Unit, Unit> ToggleCommand { get; }
    public ReactiveCommand<Unit, Unit> ForgetCommand { get; }
}
