// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Appliance;

internal interface IBluetoothService
{
    Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BluetoothDevice>> ScanAsync(CancellationToken cancellationToken = default);
    Task<BluetoothActionResult> ConnectAsync(string mac, CancellationToken cancellationToken = default);
}

/// <summary>
/// Drives Bluetooth through BlueZ's bluetoothctl one-shot commands. Scan powers the controller on and
/// runs a timed discovery; connect pairs + trusts + connects so A2DP comes up and PipeWire exposes the
/// device as a sink (then selectable via IAudioOutputService).
/// </summary>
/// <param name="logger"></param>
internal sealed class BluetoothService(ILogger<BluetoothService> logger) : IBluetoothService
{
    private const int ScanSeconds = 8;

    public async Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default)
    {
        var (exitCode, stdout, _) = await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "list");
        return exitCode == 0 && !string.IsNullOrWhiteSpace(stdout);
    }

    public async Task<IReadOnlyList<BluetoothDevice>> ScanAsync(CancellationToken cancellationToken = default)
    {
        await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "power", "on");
        await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "--timeout", ScanSeconds.ToString(), "scan",
            "on");

        var (exitCode, stdout, stderr) = await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "devices");
        if (exitCode != 0)
        {
            logger.LogWarning("bluetoothctl devices failed: {Error}", stderr);
            return [];
        }

        var (_, connectedOut, _) =
            await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "devices", "Connected");
        var connected = ParseMacs(connectedOut);

        var devices = new List<BluetoothDevice>();
        foreach (var (mac, name) in ParseDevices(stdout))
        {
            devices.Add(new BluetoothDevice(mac, name, connected.Contains(mac)));
        }

        return devices;
    }

    public async Task<BluetoothActionResult> ConnectAsync(string mac, CancellationToken cancellationToken = default)
    {
        await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "power", "on");
        // Pair may fail harmlessly if the device is already paired — connect is the authoritative step.
        await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "pair", mac);
        await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "trust", mac);

        var (exitCode, _, stderr) = await ProcessRunner.RunAsync("bluetoothctl", cancellationToken, "connect", mac);
        return exitCode == 0
            ? new BluetoothActionResult(true, null)
            : new BluetoothActionResult(false, stderr.OrFallback("Connection failed."));
    }

    // bluetoothctl device lines read "Device AA:BB:CC:DD:EE:FF Friendly Name". Devices whose name is just
    // the address (never resolved a name) are skipped — they're rarely speakers and unhelpful to show.
    private static IEnumerable<(string Mac, string Name)> ParseDevices(string output)
    {
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || parts[0] != "Device")
            {
                continue;
            }

            var mac = parts[1];
            var name = parts[2].Trim();
            if (!string.IsNullOrEmpty(name) && name.Replace('_', ':') != mac)
            {
                yield return (mac, name);
            }
        }
    }

    private static HashSet<string> ParseMacs(string output)
    {
        return ParseDevices(output).Select(d => d.Mac).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// A Bluetooth device discovered (or known) by the controller. Mac is the stable address used to
/// pair/connect; Connected indicates it is already in use (so it shows as an audio output, not a
/// pairable candidate).
/// </summary>
/// <param name="Mac"></param>
/// <param name="Name"></param>
/// <param name="Connected"></param>
internal sealed record BluetoothDevice(string Mac, string Name, bool Connected);

internal sealed record BluetoothActionResult(bool Success, string? Error);