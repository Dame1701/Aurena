// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

// One reference to a native object, released exactly once: by Dispose, or by the finalizer if Dispose was
// missed. There are no toggle references and no wrapper cache, so the native object's lifetime is the plain
// refcount and nothing else. A missed Dispose costs a late unref on the finalizer thread, which GStreamer's
// atomic refcounting allows -- not a deferred unref queued onto the GLib loop.
internal abstract class GstHandle : SafeHandle
{
    protected GstHandle(nint reference) : base(0, ownsHandle: true) => SetHandle(reference);

    public override bool IsInvalid => handle == 0;

    // The raw pointer, for a call made while this handle is known to be alive.
    public nint Pointer => handle;
}

// A GstObject (element, pad, bus).
internal sealed class GstObjectHandle : GstHandle
{
    private GstObjectHandle(nint reference) : base(reference)
    {
    }

    // For a transfer-full return: the reference is already ours.
    public static GstObjectHandle? TakeFull(nint reference) => reference == 0 ? null : new GstObjectHandle(reference);

    // For a transfer-floating return (element factories, parse_launch): sink the floating reference so it
    // becomes the one we own. A return that is not floating already carries a full reference for us.
    public static GstObjectHandle? TakeFloating(nint reference)
    {
        if (reference == 0)
        {
            return null;
        }

        if (g_object_is_floating(reference) != 0)
        {
            gst_object_ref_sink(reference);
        }

        return new GstObjectHandle(reference);
    }

    // For a borrowed pointer: takes a reference of our own.
    public static GstObjectHandle? Ref(nint borrowed) => borrowed == 0 ? null : new GstObjectHandle(gst_object_ref(borrowed));

    protected override bool ReleaseHandle()
    {
        gst_object_unref(handle);
        return true;
    }
}

// A GstMiniObject (caps, message, tag list, sample).
internal sealed class GstMiniObjectHandle : GstHandle
{
    private GstMiniObjectHandle(nint reference) : base(reference)
    {
    }

    public static GstMiniObjectHandle? TakeFull(nint reference) => reference == 0 ? null : new GstMiniObjectHandle(reference);

    // For a borrowed pointer that must outlive its owner: takes a reference of our own.
    public static GstMiniObjectHandle? Ref(nint borrowed) => borrowed == 0 ? null : new GstMiniObjectHandle(gst_mini_object_ref(borrowed));

    protected override bool ReleaseHandle()
    {
        gst_mini_object_unref(handle);
        return true;
    }
}

// A plain GObject (the discoverer and its info objects, which are not GstObjects).
internal sealed class GObjectHandle : GstHandle
{
    private GObjectHandle(nint reference) : base(reference)
    {
    }

    public static GObjectHandle? TakeFull(nint reference) => reference == 0 ? null : new GObjectHandle(reference);

    public static GObjectHandle? Ref(nint borrowed) => borrowed == 0 ? null : new GObjectHandle(g_object_ref(borrowed));

    protected override bool ReleaseHandle()
    {
        g_object_unref(handle);
        return true;
    }
}
