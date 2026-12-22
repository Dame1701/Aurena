// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>Sees one buffer passing a pad, on the streaming thread. Must not throw.</summary>
internal delegate void GstBufferObserver(GstProbedBuffer buffer);

/// <summary>A buffer shown to a probe, valid only for the length of the call.</summary>
internal readonly ref struct GstProbedBuffer
{
    private readonly nint _pad;

    internal GstProbedBuffer(nint pad, ReadOnlySpan<byte> data)
    {
        _pad = pad;
        Data = data;
    }

    /// <summary>The buffer's bytes, mapped read-only.</summary>
    public ReadOnlySpan<byte> Data { get; }

    /// <summary>The caps the pad has negotiated, which describe <see cref="Data" />. Ours to dispose.</summary>
    public GstCaps? PadCaps() => GstCaps.TakeFull(gst_pad_get_current_caps(_pad));
}

/// <summary>
///     A read-only buffer probe on a pad. It takes no part in negotiation and cannot change what it is shown.
/// </summary>
/// <remarks>
///     GStreamer holds the probe for the length of a call already in progress, and frees the observer's
///     GCHandle through the destroy notify only after that, so disposing from any thread is safe. The observer
///     may be called once more after <see cref="Dispose" /> returns.
/// </remarks>
internal sealed unsafe class GstBufferProbe : IDisposable
{
    private readonly GstObjectHandle _pad;
    private ulong _id;

    internal GstBufferProbe(GstObjectHandle pad, GstBufferObserver observer)
    {
        _pad = pad;
        var state = GCHandle.Alloc(observer);
        _id = gst_pad_add_probe(
            pad.Pointer,
            GstPadProbeType.Buffer,
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, GstPadProbeReturn>)&OnProbe,
            GCHandle.ToIntPtr(state),
            (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FreeState);
    }

    public void Dispose()
    {
        var id = Interlocked.Exchange(ref _id, 0);
        if (id != 0)
        {
            gst_pad_remove_probe(_pad.Pointer, id);
        }

        _pad.Dispose();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static GstPadProbeReturn OnProbe(nint pad, nint info, nint userData)
    {
        try
        {
            var buffer = gst_pad_probe_info_get_buffer(info);
            GstMapInfo map;
            if (buffer != 0 && gst_buffer_map(buffer, &map, GstMapFlags.Read) != 0)
            {
                try
                {
                    var observer = (GstBufferObserver)GCHandle.FromIntPtr(userData).Target!;
                    observer(new GstProbedBuffer(pad, new ReadOnlySpan<byte>(map.Data, checked((int)map.Size))));
                }
                finally
                {
                    gst_buffer_unmap(buffer, &map);
                }
            }
        }
        catch
        {
            // An observer that trips must not take the stream with it.
        }

        return GstPadProbeReturn.Ok;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FreeState(nint userData) => GCHandle.FromIntPtr(userData).Free();
}
