// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Audio;

namespace Aurena.Tests.Audio;

// When a hold has to be let go and the device to hold chosen again.
//
// Holding a device under hog mode moves the system's default off it, so "the default is not the device we
// hold" is true the whole time we hold one and can never be the signal. What distinguishes a monitor being
// plugged in from the machine falling back off the device we took is that the fallback is always a device
// that was already there — so the question is not whether the default moved, but whether it moved onto
// something that was not there when we last looked.
[SupportedOSPlatform("macos")]
public sealed class MacExclusiveHoldTests
{
    [Fact]
    public void TheMachineFallingBackOffTheDeviceWeHold_IsNotAnArrival()
    {
        // What happens every single time hog mode is taken: macOS stops offering the held device as
        // everyone's default and names another. Reading that as a new device would have Aurena let go of
        // the device it just took, take the fallback, be moved off that one in turn, and never settle.
        var seen = new HashSet<uint> { 87, 104, 114 };

        Assert.False(MacOutputDeviceRate.ADeviceHasArrived(seen, currentDefault: 104));
    }

    [Fact]
    public void TheMachineDefaultingToADeviceThatWasNotThere_IsAnArrival()
    {
        // The monitor going in: macOS makes the new device the default, and it is one we had never
        // enumerated. This is the case where the hold is on the wrong device and only saying so moves it.
        var seen = new HashSet<uint> { 87, 104 };

        Assert.True(MacOutputDeviceRate.ADeviceHasArrived(seen, currentDefault: 114));
    }

    [Fact]
    public void BeforeAnythingHasBeenSeen_NothingHasArrived()
    {
        // No information is never a change — the same rule the device token follows. The first look
        // enumerates everything, and calling all of it new would drop a hold taken moments earlier.
        Assert.False(MacOutputDeviceRate.ADeviceHasArrived(new HashSet<uint>(), currentDefault: 114));
    }

    [Fact]
    public void ADefaultThatCannotBeRead_IsNotAnArrival()
    {
        // Zero is CoreAudio saying it does not know, which is the state a device mid-swap reports. Acting
        // on it would let go of a good hold on the strength of an answer that means nothing.
        var seen = new HashSet<uint> { 87, 104 };

        Assert.False(MacOutputDeviceRate.ADeviceHasArrived(seen, currentDefault: 0));
    }
}
