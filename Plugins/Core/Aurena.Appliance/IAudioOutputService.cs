// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Aurena.Appliance;

internal enum AudioOutputKind
{
    Speaker,
    Hdmi,
    Usb,
    Bluetooth
}

// One audio output the kiosk can route to. Id is the PipeWire/Pulse sink name (stable handle used to set
// the default); Name is the friendly description shown to the user; IsDefault marks the active output.
internal sealed record AudioOutput(string Id, string Name, bool IsDefault, AudioOutputKind Kind);

// Lists and switches the system audio output. On switch the PCM bridge re-targets the chosen sink
// explicitly (via AudioOutputDeviceChangedEvent); setting the default also points volume/mute at it.
internal interface IAudioOutputService
{
    Task<IReadOnlyList<AudioOutput>> GetOutputsAsync(CancellationToken cancellationToken = default);
    Task SetDefaultAsync(string id, CancellationToken cancellationToken = default);

    // Master volume (0-100) of the current default output.
    Task<int> GetVolumeAsync(CancellationToken cancellationToken = default);
    Task SetVolumeAsync(int percent, CancellationToken cancellationToken = default);

    // Mute state of the current default output (independent of its volume level).
    Task<bool> GetMuteAsync(CancellationToken cancellationToken = default);
    Task SetMuteAsync(bool muted, CancellationToken cancellationToken = default);
}