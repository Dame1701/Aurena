// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using ReactiveUI;

namespace Aurena.Appliance;

// One discovered, not-yet-connected Bluetooth device in the kiosk audio section. Tapping it pairs and
// connects; IsConnecting drives a per-row spinner while that runs.
internal sealed class BluetoothDeviceViewModel : ReactiveObject
{
    private bool _isConnecting;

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
        get => _isConnecting;
        set => this.RaiseAndSetIfChanged(ref _isConnecting, value);
    }

    public ReactiveCommand<Unit, Unit> ConnectCommand { get; }
}