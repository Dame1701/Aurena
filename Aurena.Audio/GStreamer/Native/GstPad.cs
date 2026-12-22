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
    ///     Shows <paramref name="observer" /> every buffer that passes this pad until the returned probe is
    ///     disposed. The probe takes a reference of its own to the pad.
    /// </summary>
    internal GstBufferProbe AddBufferProbe(GstBufferObserver observer)
        => new(GstObjectHandle.Ref(Pointer)!, observer);

    /// <summary>The caps the pad has negotiated, or null before negotiation. Ours to dispose.</summary>
    public GstCaps? GetCurrentCaps() => GstCaps.TakeFull(gst_pad_get_current_caps(_handle.Pointer));
}
