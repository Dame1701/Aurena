// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;

namespace Aurena.Audio.GStreamer.Native;

// Enums mirror GStreamer's values exactly; they cross the boundary as ints.

public enum GstState
{
    VoidPending = 0,
    Null = 1,
    Ready = 2,
    Paused = 3,
    Playing = 4
}

public enum GstStateChangeReturn
{
    Failure = 0,
    Success = 1,
    Async = 2,
    NoPreroll = 3
}

[Flags]
public enum GstMessageType : uint
{
    Eos = 1 << 0,
    Error = 1 << 1,
    Warning = 1 << 2,
    Tag = 1 << 4,
    StateChanged = 1 << 6,
    Element = 1 << 15,
    AsyncDone = 1 << 21
}

public enum GstFlowReturn
{
    Ok = 0,
    NotLinked = -1,
    Flushing = -2,
    Eos = -3,
    NotNegotiated = -4,
    Error = -5
}

[Flags]
internal enum GstParseFlags
{
    // Without it, an unknown element or property still returns a partial pipeline alongside the error.
    FatalErrors = 1
}

[Flags]
internal enum GstMapFlags
{
    Read = 1,
    Write = 2
}

// The one format Aurena queries and seeks in.
internal enum GstFormat
{
    Time = 3
}

[Flags]
internal enum GstSeekFlags
{
    Flush = 1,
    Accurate = 2
}

internal enum GstSeekType
{
    None = 0,
    Set = 1
}

internal enum GstPadProbeType
{
    Buffer = 1 << 4
}

internal enum GstPadProbeReturn
{
    Ok = 1
}

[Flags]
internal enum GstBufferFlags
{
    // GST_MINI_OBJECT_FLAG_LAST << 2.
    Discont = 1 << 6
}

public enum GstDiscovererResult
{
    Ok = 0,
    UriInvalid = 1,
    Error = 2,
    Timeout = 3,
    Busy = 4,
    MissingPlugins = 5
}

// The few public structs read by field rather than accessor. Each is part of GStreamer's or GLib's frozen 1.x
// ABI, and none has an accessor function to use instead.

// GstMapInfo: filled by gst_buffer_map.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GstMapInfo
{
    public nint Memory;
    public GstMapFlags Flags;
    public byte* Data;
    public nuint Size;
    public nuint MaxSize;
    public fixed long UserData[4];
    public fixed long Reserved[4];
}

// The GstMiniObject every message, event and buffer begins with: 64 bytes on every 64-bit target.
[StructLayout(LayoutKind.Sequential)]
internal struct GstMiniObjectHead
{
    public nuint MiniObjectType;
    public int RefCount;
    public int LockState;
    public uint Flags;
    public nint Copy;
    public nint Dispose;
    public nint Free;
    public uint PrivateUint;
    public nint PrivatePointer;
}

// GstMessage's type and source. GStreamer exposes them only through the GST_MESSAGE_TYPE and GST_MESSAGE_SRC
// macros, which are these field reads.
[StructLayout(LayoutKind.Sequential)]
internal struct GstMessageHead
{
    public GstMiniObjectHead MiniObject;
    public GstMessageType Type;
    public ulong Timestamp;
    public nint Source;
}

// GstBuffer's timestamps. GStreamer has no setter for them, only the GST_BUFFER_PTS and GST_BUFFER_DURATION
// macros, which are these field writes. GstNativePlaybackTests proves the offsets by timing a synced sink.
[StructLayout(LayoutKind.Sequential)]
internal struct GstBufferHead
{
    public GstMiniObjectHead MiniObject;
    public nint Pool;
    public ulong Pts;
    public ulong Dts;
    public ulong Duration;
}

// The callbacks gst_app_src_set_callbacks copies: three callbacks and four reserved pointers in every release
// from 1.20 to 1.28.
[StructLayout(LayoutKind.Sequential)]
internal struct GstAppSrcCallbacks
{
    public nint NeedData;
    public nint EnoughData;
    public nint SeekData;
    public nint Reserved0;
    public nint Reserved1;
    public nint Reserved2;
    public nint Reserved3;
}

// GValue: 24 bytes on every 64-bit target, with the type first. Initialised and read only through the g_value_*
// functions; it is declared so one can live on the stack while a property is set.
[StructLayout(LayoutKind.Sequential)]
internal struct GValue
{
    public nuint Type;
    public long Data0;
    public long Data1;
}

// GError: the message is read by field everywhere GLib is used from C.
[StructLayout(LayoutKind.Sequential)]
internal struct GError
{
    public uint Domain;
    public int Code;
    public nint Message;
}

// GList: a node of the lists the discoverer returns.
[StructLayout(LayoutKind.Sequential)]
internal struct GList
{
    public nint Data;
    public nint Next;
    public nint Previous;
}

// The callbacks gst_app_sink_set_callbacks copies. Seven pointers in every release from 1.20 (four callbacks
// and three reserved) to 1.28 (five and two), so one layout serves the whole supported range.
[StructLayout(LayoutKind.Sequential)]
internal struct GstAppSinkCallbacks
{
    public nint Eos;
    public nint NewPreroll;
    public nint NewSample;
    public nint NewEvent;
    public nint ProposeAllocation;
    public nint Reserved0;
    public nint Reserved1;
}
