// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Audio;
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// Which device macOS's sink opens. autoaudiosink opens whatever the system calls default, and taking a
// device under hog mode moves the default off it — so the sink that was playing ends up pointed at a
// different device, or at nothing. Holding a device is therefore the signal to name it to the sink.
//
// Building the element needs GStreamer initialised, which these deliberately do not do: what is worth
// pinning is the decision (pin when held, do not when not), and that is readable without a pipeline.
[SupportedOSPlatform("macos")]
public sealed class MacAudioSinkFactoryTests
{
    private static MacAudioSinkFactory Create(MacHeldOutputDevice device)
        => new(device, NullLogger<MacAudioSinkFactory>.Instance);

    [Fact]
    public void TheRateIsNotReachedByOpeningTheDevice_SoItClaimsNoExclusivePath()
    {
        // macOS writes the device's shared rate instead, and the coordinator picks its route from this.
        // Claiming an exclusive open here would send it down the Windows/Linux path, which macOS has no
        // element for — the sink would be built and then never play.
        Assert.False(Create(new MacHeldOutputDevice()).SupportsExclusive);
    }

    [Fact]
    public void HoldingADevice_IsWhatMakesTheSinkNeedNaming()
    {
        // The factory reads the held id at Create time rather than being handed one, so that a sink
        // re-opened after hog mode is taken picks the pin up without the bridge learning about devices.
        var device = new MacHeldOutputDevice();
        Assert.Equal(0u, device.Held);

        device.Hold(73);

        Assert.Equal(73u, device.Held);
        Assert.True(device.TryGetTarget(out var target) && target == 73u);
    }
}
