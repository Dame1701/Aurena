// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Aurena.Appliance;

// In-memory stand-in for the pactl + bluetoothctl services used under --testmode, so the audio-output
// section can be exercised on a dev box. Implements both interfaces over one shared state so the demo
// flow is coherent: scan finds speakers, connecting one adds it as an output and makes it the default.
internal sealed class FakeAudioStack : IAudioOutputService, IBluetoothService
{
    private readonly HashSet<string> _connected = [];

    private readonly List<AudioOutput> _outputs =
    [
        new("alsa_output.hdmi", "HDMI Output", true, AudioOutputKind.Hdmi),
        new("alsa_output.usb-dac", "USB DAC", false, AudioOutputKind.Usb)
    ];

    private readonly Dictionary<string, string> _pairable = new()
    {
        ["AA:BB:CC:00:00:01"] = "JBL Flip 6",
        ["AA:BB:CC:00:00:02"] = "Bose SoundLink Mini",
        ["AA:BB:CC:00:00:03"] = "Sony SRS-XB23"
    };

    private bool _muted;
    private int _volume = 60;

    public async Task<IReadOnlyList<AudioOutput>> GetOutputsAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(150), cancellationToken);
        return _outputs.ToList();
    }

    public async Task SetDefaultAsync(string id, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        for (var i = 0; i < _outputs.Count; i++)
        {
            _outputs[i] = _outputs[i] with { IsDefault = _outputs[i].Id == id };
        }
    }

    public Task<int> GetVolumeAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_volume);
    }

    public async Task SetVolumeAsync(int percent, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        _volume = Math.Clamp(percent, 0, 100);
    }

    public Task<bool> GetMuteAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_muted);
    }

    public async Task SetMuteAsync(bool muted, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        _muted = muted;
    }

    public Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(true);
    }

    public async Task<IReadOnlyList<BluetoothDevice>> ScanAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        return _pairable
            .Select(p => new BluetoothDevice(p.Key, p.Value, _connected.Contains(p.Key)))
            .ToList();
    }

    public async Task<BluetoothActionResult> ConnectAsync(string mac, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(900), cancellationToken);
        if (!_pairable.TryGetValue(mac, out var name))
        {
            return new BluetoothActionResult(false, "Device no longer in range.");
        }

        _connected.Add(mac);
        var id = $"bluez_output.{mac.Replace(':', '_')}";
        if (_outputs.All(o => o.Id != id))
        {
            _outputs.Add(new AudioOutput(id, name, false, AudioOutputKind.Bluetooth));
        }

        await SetDefaultAsync(id, cancellationToken);
        return new BluetoothActionResult(true, null);
    }
}