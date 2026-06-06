// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Audora.Appliance;

// Drives audio output through PipeWire/PulseAudio's CLI (pactl). Enumerates sinks, marks the default,
// and on switch sets the default sink AND moves every live stream so playback follows immediately.
public sealed class PactlAudioOutputService(ILogger<PactlAudioOutputService> logger) : IAudioOutputService
{
    public async Task<IReadOnlyList<AudioOutput>> GetOutputsAsync(CancellationToken cancellationToken = default)
    {
        var (_, defaultSink, _) = await ProcessRunner.RunAsync("pactl", cancellationToken, "get-default-sink");
        var (exitCode, stdout, stderr) = await ProcessRunner.RunAsync("pactl", cancellationToken, "list", "sinks");
        if (exitCode != 0)
        {
            logger.LogWarning("pactl list sinks failed: {Error}", stderr);
            return [];
        }

        var outputs = new List<AudioOutput>();
        foreach (var block in stdout.Split("Sink #", StringSplitOptions.RemoveEmptyEntries))
        {
            var name = FieldValue(block, "Name:");
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var description = FieldValue(block, "Description:");
            var bus = PropertyValue(block, "device.bus");
            outputs.Add(new AudioOutput(
                name,
                string.IsNullOrEmpty(description) ? name : description,
                name == defaultSink,
                DetermineKind(name, bus)));
        }

        return outputs;
    }

    public async Task SetDefaultAsync(string id, CancellationToken cancellationToken = default)
    {
        await ProcessRunner.RunAsync("pactl", cancellationToken, "set-default-sink", id);

        var (exitCode, stdout, _) = await ProcessRunner.RunAsync("pactl", cancellationToken, "list", "short", "sink-inputs");
        if (exitCode != 0)
        {
            return;
        }

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = line.Split('\t', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.IsNullOrEmpty(index))
            {
                await ProcessRunner.RunAsync("pactl", cancellationToken, "move-sink-input", index, id);
            }
        }
    }

    public async Task<int> GetVolumeAsync(CancellationToken cancellationToken = default)
    {
        var (exitCode, stdout, _) = await ProcessRunner.RunAsync("pactl", cancellationToken, "get-sink-volume", "@DEFAULT_SINK@");
        if (exitCode != 0)
        {
            return 0;
        }

        // "Volume: front-left: 45000 / 69% / -9.36 dB, front-right: ..." — read the first percentage.
        var percentIndex = stdout.IndexOf('%');
        if (percentIndex <= 0)
        {
            return 0;
        }

        var start = percentIndex;
        while (start > 0 && char.IsDigit(stdout[start - 1]))
        {
            start--;
        }

        return int.TryParse(stdout[start..percentIndex], out var percent) ? percent : 0;
    }

    public async Task SetVolumeAsync(int percent, CancellationToken cancellationToken = default)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        await ProcessRunner.RunAsync("pactl", cancellationToken, "set-sink-volume", "@DEFAULT_SINK@", $"{clamped}%");
    }

    public async Task<bool> GetMuteAsync(CancellationToken cancellationToken = default)
    {
        var (exitCode, stdout, _) = await ProcessRunner.RunAsync("pactl", cancellationToken, "get-sink-mute", "@DEFAULT_SINK@");
        // "Mute: yes" / "Mute: no".
        return exitCode == 0 && stdout.Contains("yes", StringComparison.OrdinalIgnoreCase);
    }

    public async Task SetMuteAsync(bool muted, CancellationToken cancellationToken = default)
    {
        await ProcessRunner.RunAsync("pactl", cancellationToken, "set-sink-mute", "@DEFAULT_SINK@", muted ? "1" : "0");
    }

    private static AudioOutputKind DetermineKind(string name, string bus)
    {
        if (name.StartsWith("bluez", StringComparison.OrdinalIgnoreCase))
        {
            return AudioOutputKind.Bluetooth;
        }

        if (name.Contains("hdmi", StringComparison.OrdinalIgnoreCase))
        {
            return AudioOutputKind.Hdmi;
        }

        if (bus.Equals("usb", StringComparison.OrdinalIgnoreCase) || name.Contains("usb", StringComparison.OrdinalIgnoreCase))
        {
            return AudioOutputKind.Usb;
        }

        return AudioOutputKind.Speaker;
    }

    // A "Field:" line in pactl's verbose output, e.g. "    Name: alsa_output...." — returns the value
    // after the first colon on the first matching line.
    private static string FieldValue(string block, string field)
    {
        foreach (var line in block.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith(field, StringComparison.Ordinal))
            {
                return trimmed[field.Length..].Trim();
            }
        }

        return string.Empty;
    }

    // A "key = value" property line inside the block's Properties section, e.g. device.bus = "usb".
    private static string PropertyValue(string block, string key)
    {
        foreach (var line in block.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith(key + " =", StringComparison.Ordinal))
            {
                return trimmed[(trimmed.IndexOf('=') + 1)..].Trim().Trim('"');
            }
        }

        return string.Empty;
    }
}
