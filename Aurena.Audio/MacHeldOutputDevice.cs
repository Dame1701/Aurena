// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using static Aurena.Audio.MacCoreAudio;

namespace Aurena.Audio;

/// <summary>
///     Which output device Aurena's questions are about: the one it holds, or the system default.
///     <para>
///         <b>Why this exists.</b> Taking a device under hog mode can move the system's default output off
///         it — nothing else may use it, so macOS stops offering it as everyone's default. Every query
///         phrased as "the default output device" then answers about a different device, or about none:
///         the rate reads 0, the volume reports no control, and both are wrong about the device actually
///         being played. Observed exactly that way — the rate read 44100 one millisecond after hog mode
///         was taken and 0 twelve milliseconds later.
///     </para>
///     <para>
///         <see cref="MacOutputDeviceRate" /> already had this right for releasing hog mode, and for the
///         same stated reason: the id we took is the id we must address. This makes that the rule for
///         every question rather than only that one.
///     </para>
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacHeldOutputDevice
{
    private readonly Lock _gate = new();
    private uint _held;

    /// <summary>The device Aurena holds, or 0 for none. Read when a caller needs to know if it holds one at all.</summary>
    public uint Held
    {
        get
        {
            lock (_gate)
            {
                return _held;
            }
        }
    }

    public void Hold(uint deviceId)
    {
        lock (_gate)
        {
            _held = deviceId;
        }
    }

    /// <summary>Forget the held device, returning what it was so the caller can address it one last time.</summary>
    public uint Release()
    {
        lock (_gate)
        {
            var was = _held;
            _held = 0;
            return was;
        }
    }

    /// <summary>
    ///     The device to ask about: the held one where Aurena holds one, the system default otherwise.
    ///     False when there is neither — no device, or none resolvable.
    /// </summary>
    public bool TryGetTarget(out uint deviceId)
    {
        deviceId = Held;
        return deviceId != 0 || TryGetDefaultOutputDevice(out deviceId);
    }
}
