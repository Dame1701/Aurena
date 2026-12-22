// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Kiosk.Plugin;

// One Wi-Fi network row in the kiosk Wi-Fi panel. The toggle action connects (or prompts for a
// password) when disconnected and disconnects when this is the active network; saved networks expose a
// Forget action. Toggle/Forget call back into WifiSettingsViewModel.
internal sealed class WifiNetworkViewModel : ViewModelBase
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