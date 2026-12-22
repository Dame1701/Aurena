// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Core.Playback;
using Serilog;

namespace Aurena.OsIntegration;

/// <summary>
///     Holds a macOS power assertion for as long as something is playing, so a laptop with the lid open
///     does not suspend three tracks into an album.
///     <para>
///         Plain IOKit, no shim: the two calls take a CoreFoundation string each and return an integer, so
///         there is no Objective-C to bridge. The assertion is
///         <c>PreventUserIdleSystemSleep</c> rather than <c>PreventUserIdleDisplaySleep</c> — the screen is
///         still free to switch off, which is what someone listening in the dark wants.
///     </para>
/// </summary>
internal sealed class MacSleepInhibitor : ISleepInhibitor
{
    // Shown in `pmset -g assertions`, so it is written for whoever is working out what is keeping their
    // Mac awake rather than for us.
    private const string AssertionName = "Aurena is playing audio";
    private const string AssertionType = "PreventUserIdleSystemSleep";

    private uint _assertionId;

    public bool IsSupported => true;

    public void Acquire()
    {
        if (_assertionId != 0)
        {
            return;
        }

        var type = IOKit.CreateString(AssertionType);
        var name = IOKit.CreateString(AssertionName);
        try
        {
            var result = IOKit.IOPMAssertionCreateWithName(
                type, IOKit.AssertionLevelOn, name, out var id);
            if (result == IOKit.Success)
            {
                _assertionId = id;
                return;
            }

            // Refusal is ordinary rather than exceptional — the machine simply sleeps as it would have.
            Log.Warning("Sleep hold: macOS refused the power assertion (IOReturn {Result})", result);
        }
        finally
        {
            IOKit.CFRelease(type);
            IOKit.CFRelease(name);
        }
    }

    public void Release()
    {
        if (_assertionId == 0)
        {
            return;
        }

        var id = _assertionId;
        // Cleared first: a release that fails must not leave an id behind that a later call would release
        // a second time.
        _assertionId = 0;
        IOKit.IOPMAssertionRelease(id);
    }

    // The IOKit + CoreFoundation surface this needs, declared once. Nested rather than in a file of its
    // own because one class asks — unlike MacCoreAudio, which exists because two do.
    private static class IOKit
    {
        internal const int Success = 0; // kIOReturnSuccess
        internal const uint AssertionLevelOn = 255; // kIOPMAssertionLevelOn

        private const string IOKitFramework = "/System/Library/Frameworks/IOKit.framework/IOKit";
        private const string CoreFoundation =
            "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

        private const uint Utf8 = 0x08000100; // kCFStringEncodingUTF8

        /// <summary>A CFString the caller owns and must <see cref="CFRelease" />.</summary>
        internal static IntPtr CreateString(string value)
            => CFStringCreateWithCString(IntPtr.Zero, value, Utf8);

        [DllImport(IOKitFramework)]
        internal static extern int IOPMAssertionCreateWithName(
            IntPtr assertionType, uint assertionLevel, IntPtr assertionName, out uint assertionId);

        [DllImport(IOKitFramework)]
        internal static extern int IOPMAssertionRelease(uint assertionId);

        [DllImport(CoreFoundation)]
        internal static extern void CFRelease(IntPtr reference);

        [DllImport(CoreFoundation)]
        private static extern IntPtr CFStringCreateWithCString(
            IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, uint encoding);
    }
}
