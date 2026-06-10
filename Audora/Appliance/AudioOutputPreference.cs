// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using Audora.Core;

namespace Audora.Appliance;

// Persists the kiosk's chosen audio output so it can be restored on the next launch. The file is read
// by deploy/pi5/audora-run, which reconnects a Bluetooth speaker by MAC (if needed) and sets the
// default sink. Format is one line: "bt:<mac>" for Bluetooth, "sink:<id>" for a wired output.
internal static class AudioOutputPreference
{
    private static readonly string FilePath = Path.Combine(AudoraPaths.DataDirectory, "audio-output");

    public static void Save(AudioDeviceViewModel device)
    {
        var token = device.Kind == AudioOutputKind.Bluetooth
            ? $"bt:{MacFromSinkId(device.Id)}"
            : $"sink:{device.Id}";
        Write(token);
    }

    public static void SaveBluetooth(string mac)
    {
        Write($"bt:{mac}");
    }

    private static void Write(string token)
    {
        try
        {
            Directory.CreateDirectory(AudoraPaths.DataDirectory);
            File.WriteAllText(FilePath, token);
        }
        catch
        {
            // Best-effort: a failed preference write must never break output switching.
        }
    }

    // bluez_output.AA_BB_CC_DD_EE_FF.1 -> AA:BB:CC:DD:EE:FF
    private static string MacFromSinkId(string sinkId)
    {
        const string prefix = "bluez_output.";
        if (!sinkId.StartsWith(prefix, StringComparison.Ordinal))
        {
            return sinkId;
        }

        var rest = sinkId[prefix.Length..];
        var end = rest.IndexOf('.');
        return (end >= 0 ? rest[..end] : rest).Replace('_', ':');
    }
}