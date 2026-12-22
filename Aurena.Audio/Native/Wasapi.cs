// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Aurena.Audio.Native;

// https://learn.microsoft.com/en-us/windows/win32/coreaudio/mmdevice-api
//
// WASAPI is a COM API, and this talks to it by walking vtables by hand rather than declaring [ComImport]
// interfaces. That is deliberate: built-in COM interop is unsupported under Native AOT, which this codebase
// is working towards (docs/native-aot-assessment.md), and three calls do not justify a dependency or an
// AOT-shaped hole. Each entry below names the interface and the slot it sits in; the counts include
// IUnknown's three, which every COM vtable starts with.
[SupportedOSPlatform("windows")]
internal static class Wasapi
{
    internal const uint ClsCtxAll = 0x17;

    // The multi-threaded apartment. The callers here are a bus lane and a view-model constructor, neither
    // of which owns a message pump, so MTA is the honest declaration.
    internal const uint CoInitMultithreaded = 0;

    internal const int SFalse = 1; // COM was already initialised on this thread by someone else
    internal const int RpcChangedMode = unchecked((int)0x80010106); // already initialised, in the other mode

    // eRender (playback, not capture) and eConsole (what Windows calls "the default device").
    internal const uint DataFlowRender = 0;
    internal const uint RoleConsole = 0;

    // Handed out by value rather than exposed as fields: CoCreateInstance and Activate take their GUIDs by
    // ref, and a shared mutable static passed by ref to two threads at once is a race waiting to be written.
    internal static Guid ClsidMmDeviceEnumerator => new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    internal static Guid IidMmDeviceEnumerator => new("A95664D2-9614-4F35-A746-DE8DB63617E6");

    internal static Guid IidAudioClient => new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");

    [DllImport("ole32.dll")]
    internal static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("ole32.dll")]
    internal static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    internal static extern int CoCreateInstance(
        ref Guid classId, IntPtr outer, uint context, ref Guid interfaceId, out IntPtr instance);

    [DllImport("ole32.dll")]
    internal static extern void CoTaskMemFree(IntPtr block);

    // IUnknown::Release — vtable slot 2 on every interface here.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate uint ReleaseDelegate(IntPtr self);

    // IMMDeviceEnumerator::GetDefaultAudioEndpoint — slot 4.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetDefaultAudioEndpointDelegate(IntPtr self, uint dataFlow, uint role, out IntPtr device);

    // IMMDevice::Activate — slot 3.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int ActivateDelegate(
        IntPtr self, ref Guid interfaceId, uint context, IntPtr activationParams, out IntPtr instance);

    // IMMDevice::GetId — slot 5. Hands back a CoTaskMemAlloc'd wide string naming the endpoint: stable
    // across reboots and replugs, and the only identity WASAPI offers that is.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetIdDelegate(IntPtr self, out IntPtr id);

    // IAudioClient::GetMixFormat — slot 8. The format it hands back is the shared-mode mix format: the rate
    // the Windows audio engine is actually running the endpoint at, and therefore the rate everything not
    // taking the device exclusively is resampled into.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetMixFormatDelegate(IntPtr self, out IntPtr format);

    internal const int ReleaseSlot = 2;
    internal const int GetDefaultAudioEndpointSlot = 4;
    internal const int ActivateSlot = 3;
    internal const int GetMixFormatSlot = 8;
    internal const int GetIdSlot = 5;

    // WAVEFORMATEX.nSamplesPerSec — the third field, after wFormatTag and nChannels (two shorts).
    internal const int MixFormatSampleRateOffset = 4;

    /// <summary>The delegate for one slot of a COM object's vtable, ready to call.</summary>
    internal static T Method<T>(IntPtr comObject, int slot) where T : Delegate
    {
        var vtable = Marshal.ReadIntPtr(comObject);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, slot * IntPtr.Size));
    }

    internal static void Release(IntPtr comObject)
    {
        if (comObject != IntPtr.Zero)
        {
            Method<ReleaseDelegate>(comObject, ReleaseSlot)(comObject);
        }
    }
}
