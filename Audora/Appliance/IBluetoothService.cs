// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Audora.Appliance;

// A Bluetooth device discovered (or known) by the controller. Mac is the stable address used to
// pair/connect; Connected indicates it is already in use (so it shows as an audio output, not a
// pairable candidate).
public sealed record BluetoothDevice(string Mac, string Name, bool Connected);

public sealed record BluetoothActionResult(bool Success, string? Error);

// Drives Bluetooth via BlueZ's bluetoothctl: scans for nearby speakers and pairs/trusts/connects the
// chosen one. Once connected, the device surfaces through IAudioOutputService as a selectable sink.
public interface IBluetoothService
{
    Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BluetoothDevice>> ScanAsync(CancellationToken cancellationToken = default);
    Task<BluetoothActionResult> ConnectAsync(string mac, CancellationToken cancellationToken = default);
}
