// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using ReactiveUI;

namespace Kiosk.Plugin;

// One discovered, not-yet-connected Bluetooth device in the kiosk audio section. Tapping it pairs and
// connects; IsConnecting drives a per-row spinner while that runs.
internal sealed class BluetoothDeviceViewModel : ViewModelBase
{

    public BluetoothDeviceViewModel(BluetoothDevice device, Func<BluetoothDeviceViewModel, Task> connect)
    {
        Mac = device.Mac;
        Name = device.Name;

        ConnectCommand = ReactiveCommand.CreateFromTask(() => connect(this));
    }

    public string Mac { get; }
    public string Name { get; }

    public bool IsConnecting
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ConnectCommand { get; }
}