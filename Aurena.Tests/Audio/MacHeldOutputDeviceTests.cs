// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Audio;

namespace Aurena.Tests.Audio;

// Which device Aurena's questions are about once it holds one. Taking a device under hog mode can move the
// system's default output off it, and every query phrased as "the default output device" then answers
// about a different device or none at all — observed as the rate reading 44100 one millisecond after hog
// mode was taken and 0 twelve milliseconds later, and as the volume reporting no control on a device that
// has one.
//
// Only the holding rule is tested here. What the platform answers when nothing is held is CoreAudio's
// business — it needs an audio session, and what a test host gets varies with how the run is hosted, so
// asserting it would pin the harness rather than the code.
[SupportedOSPlatform("macos")]
public sealed class MacHeldOutputDeviceTests
{
    [Fact]
    public void WhileHoldingADevice_ThatIsTheOneEveryQuestionIsAbout()
    {
        var device = new MacHeldOutputDevice();

        device.Hold(42);

        Assert.True(device.TryGetTarget(out var target));
        Assert.Equal(42u, target);
    }

    [Fact]
    public void ReleasingHandsBackWhatWasHeld_SoItCanBeAddressedOneLastTime()
    {
        // The release itself has to talk to the device it took — putting the rate back, giving the volume
        // back — and it is the last moment anything can.
        var device = new MacHeldOutputDevice();
        device.Hold(42);

        Assert.Equal(42u, device.Release());
        Assert.Equal(0u, device.Held);
    }

    [Fact]
    public void ReleasingTwice_ReportsNothingHeldTheSecondTime()
    {
        // Release is reached from both the settings change and Dispose, so it runs twice in an ordinary
        // quit. The second must be a no-op rather than an attempt to address device 0.
        var device = new MacHeldOutputDevice();
        device.Hold(7);
        device.Release();

        Assert.Equal(0u, device.Release());
    }
}
