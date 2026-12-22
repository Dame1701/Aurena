// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>A reference to a GstPad, released on Dispose.</summary>
public sealed class GstPad : IDisposable
{
    private readonly GstObjectHandle _handle;

    private GstPad(GstObjectHandle handle) => _handle = handle;

    internal nint Pointer => _handle.Pointer;

    public void Dispose() => _handle.Dispose();

    internal static GstPad? TakeFull(nint pad) => GstObjectHandle.TakeFull(pad) is { } handle ? new GstPad(handle) : null;

    /// <summary>
    ///     A static pad of an element the old gstreamer-sharp binding owns, through its raw handle. A bridge for
    ///     the migration only: it goes once its callers' pipelines are on this binding.
    /// </summary>
    public static GstPad? GetStaticPad(nint element, string name) => TakeFull(gst_element_get_static_pad(element, name));

    /// <summary>The caps the pad has negotiated, or null before negotiation. Ours to dispose.</summary>
    public GstCaps? GetCurrentCaps() => GstCaps.TakeFull(gst_pad_get_current_caps(_handle.Pointer));
}
