// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;

namespace Aurena.Audio;

/// <summary>
///     The CoreAudio surface Aurena talks to, declared once.
///     <para>
///         Two classes ask the same framework different questions — <see cref="MacOutputDeviceRate" /> about
///         the device's rate and who holds it, <see cref="MacOutputDeviceVolume" /> about its level — and a
///         P/Invoke declared twice is a mismatch waiting to happen: the second copy is the one that gets
///         edited, and a wrong signature corrupts the stack rather than failing to compile.
///     </para>
///     <para>
///         Only the plumbing lives here. What a property <i>means</i>, when it is worth asking, and what to
///         do when the answer is no all belong to the class that asks.
///     </para>
/// </summary>
internal static class MacCoreAudio
{
    internal const string Framework = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    internal const uint SystemObject = 1; // kAudioObjectSystemObject
    internal const uint DefaultOutputDevice = 0x644F7574; // 'dOut'
    internal const uint Devices = 0x64657623; // 'dev#'
    internal const uint NominalSampleRate = 0x6E737274; // 'nsrt'
    internal const uint AvailableNominalSampleRates = 0x6E737223; // 'nsr#'
    internal const uint HogMode = 0x6F696E6B; // 'oink'
    internal const uint Streams = 0x73746D23; // 'stm#'
    internal const uint PhysicalFormat = 0x70667420; // 'pft ' — note the trailing space
    internal const uint AvailablePhysicalFormats = 0x70667461; // 'pfta'
    internal const uint VolumeScalar = 0x766F6C6D; // 'volm'
    internal const uint Mute = 0x6D757465; // 'mute'

    /// <summary>Linear PCM — 'lpcm'. Anything else on an output stream is an encoded passthrough format.</summary>
    internal const uint LinearPcm = 0x6C70636D;

    // AudioFormatFlags, as AudioFormatDescription.h spells them. Only the ones a choice turns on are here.
    internal const uint FormatFlagIsFloat = 1 << 0;
    internal const uint FormatFlagIsSignedInteger = 1 << 2;
    internal const uint FormatFlagIsPacked = 1 << 3;

    internal const uint ScopeGlobal = 0x676C6F62; // 'glob'
    internal const uint ScopeOutput = 0x6F757470; // 'outp'
    internal const uint ElementMain = 0;

    /// <summary>
    ///     A property address in the global scope on the main element — how the device-wide properties
    ///     (rate, hog mode) are addressed.
    /// </summary>
    internal static AudioObjectPropertyAddress Address(uint selector)
        => Address(selector, ScopeGlobal, ElementMain);

    /// <summary>
    ///     A property address in an explicit scope and element. Volume needs both: it lives in the output
    ///     scope, and a device that has no main-element control still has one per channel.
    /// </summary>
    internal static AudioObjectPropertyAddress Address(uint selector, uint scope, uint element)
        => new()
        {
            Selector = selector,
            Scope = scope,
            Element = element
        };

    /// <summary>
    ///     Which device the system is playing through, or false when it cannot be read. Everything else
    ///     here is addressed against it, and it can change while Aurena runs.
    /// </summary>
    internal static bool TryGetDefaultOutputDevice(out uint deviceId)
    {
        var address = Address(DefaultOutputDevice);
        var size = (uint)sizeof(uint);
        var status = AudioObjectGetPropertyData(
            SystemObject, ref address, 0, IntPtr.Zero, ref size, out deviceId);
        return status == 0 && deviceId != 0;
    }

    // Several declarations of the one C function rather than a pointer: each out parameter is blittable, so
    // the marshaller passes its address, which is exactly what CoreAudio's void* wants — and the project
    // stays free of unsafe code for the sake of a few reads.
    [DllImport(Framework)]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out uint data);

    [DllImport(Framework, EntryPoint = "AudioObjectGetPropertyData")]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out double data);

    // Volume is a Float32, not the Float64 the rate uses. Reading one with the other's declaration returns
    // a plausible-looking number rather than an error, which is the reason both are spelled out.
    [DllImport(Framework, EntryPoint = "AudioObjectGetPropertyData")]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out float data);

    // Hog mode is a pid_t, so it needs a signed pair of its own: -1 means nobody holds the device, which an
    // unsigned read would report as four billion.
    [DllImport(Framework, EntryPoint = "AudioObjectGetPropertyData")]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out int data);

    // A stream's format. Forty bytes of struct rather than a scalar, and the one place where reading with
    // the wrong declaration would not merely mis-report but walk off the end of the buffer CoreAudio filled.
    [DllImport(Framework, EntryPoint = "AudioObjectGetPropertyData")]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        out AudioStreamBasicDescription data);

    [DllImport(Framework, EntryPoint = "AudioObjectGetPropertyData")]
    internal static extern int AudioObjectGetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        ref uint dataSize,
        IntPtr data);

    [DllImport(Framework)]
    internal static extern int AudioObjectGetPropertyDataSize(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        out uint dataSize);

    [DllImport(Framework)]
    internal static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref double data);

    [DllImport(Framework, EntryPoint = "AudioObjectSetPropertyData")]
    internal static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref float data);

    [DllImport(Framework, EntryPoint = "AudioObjectSetPropertyData")]
    internal static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref int data);

    [DllImport(Framework, EntryPoint = "AudioObjectSetPropertyData")]
    internal static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref uint data);

    [DllImport(Framework, EntryPoint = "AudioObjectSetPropertyData")]
    internal static extern int AudioObjectSetPropertyData(
        uint objectId,
        ref AudioObjectPropertyAddress address,
        uint qualifierDataSize,
        IntPtr qualifierData,
        uint dataSize,
        ref AudioStreamBasicDescription data);

    /// <summary>Whether the object has this property at all — the question a device without a volume fails.</summary>
    [DllImport(Framework)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool AudioObjectHasProperty(
        uint objectId, ref AudioObjectPropertyAddress address);

    /// <summary>
    ///     Whether it may be written. Separate from having it, and both matter: a device can report a
    ///     volume it will not let anyone change.
    /// </summary>
    [DllImport(Framework)]
    internal static extern int AudioObjectIsPropertySettable(
        uint objectId, ref AudioObjectPropertyAddress address, [MarshalAs(UnmanagedType.U1)] out bool settable);

    // The listener CoreAudio calls back on. Cdecl, and the addresses argument is left as a raw pointer
    // because nothing here needs to read it — being told something changed is the whole signal.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int PropertyListener(uint objectId, uint addressCount, IntPtr addresses, IntPtr clientData);

    [DllImport(Framework)]
    internal static extern int AudioObjectAddPropertyListener(
        uint objectId, ref AudioObjectPropertyAddress address, PropertyListener listener, IntPtr clientData);

    [DllImport(Framework)]
    internal static extern int AudioObjectRemovePropertyListener(
        uint objectId, ref AudioObjectPropertyAddress address, PropertyListener listener, IntPtr clientData);

    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioObjectPropertyAddress
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }

    /// <summary>
    ///     How a stream carries samples: the rate, the encoding, and — the field this was all added for —
    ///     the width. Field order and types are CoreAudio's, and must not be rearranged for tidiness.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioStreamBasicDescription
    {
        public double SampleRate;
        public uint FormatId;
        public uint FormatFlags;
        public uint BytesPerPacket;
        public uint FramesPerPacket;
        public uint BytesPerFrame;
        public uint ChannelsPerFrame;
        public uint BitsPerChannel;
        public uint Reserved;
    }

    /// <summary>
    ///     One format a stream offers, with the span of rates it offers it at. The span is there for the
    ///     same reason the nominal rate's is: a device with an adjustable clock accepts anything between
    ///     two bounds, while nearly all report a degenerate span per fixed rate. See
    ///     <see cref="CoreAudioPhysicalFormats" />.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct AudioStreamRangedDescription
    {
        public AudioStreamBasicDescription Format;
        public double MinimumSampleRate;
        public double MaximumSampleRate;
    }
}
