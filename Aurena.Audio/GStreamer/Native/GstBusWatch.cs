// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>
///     Delivers a bus's messages to a handler on the GLib loop thread until disposed.
/// </summary>
/// <remarks>
///     <para>
///         A plain GSource with an unmanaged callback, attached to the default main context that
///         <see cref="GStreamerRuntime" /> runs. There is no signal closure, so disposing from any thread is
///         safe: GLib holds the callback data for the length of a delivery already in progress, and only then
///         calls the destroy notify that frees the handler's GCHandle. The handler must tolerate one more call
///         after its owner is disposed.
///     </para>
///     <para>
///         Each message is lent to the handler with a reference of our own, released as soon as it returns, so
///         the handler must not keep it. A message holds a reference to the element that posted it.
///     </para>
/// </remarks>
public sealed unsafe class GstBusWatch : IDisposable
{
    private nint _source;

    internal GstBusWatch(nint bus, Action<GstMessage> onMessage)
    {
        _source = gst_bus_create_watch(bus);
        if (_source == 0)
        {
            throw new GstException("Could not create a bus watch");
        }

        var state = GCHandle.Alloc(onMessage);
        g_source_set_callback(
            _source,
            (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, int>)&OnMessage,
            GCHandle.ToIntPtr(state),
            (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FreeState);

        // Null is the global default context, whichever thread this runs on.
        g_source_attach(_source, 0);
    }

    public void Dispose()
    {
        var source = Interlocked.Exchange(ref _source, 0);
        if (source == 0)
        {
            return;
        }

        g_source_destroy(source);
        g_source_unref(source);
    }

    // Returning false would remove the source, so it always returns true. An exception must not unwind into
    // the GLib loop: that kills the process. Handlers log their own.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnMessage(nint bus, nint message, nint userData)
    {
        try
        {
            var handler = (Action<GstMessage>)GCHandle.FromIntPtr(userData).Target!;
            using var lent = GstMessage.Borrow(message);
            handler(lent);
        }
        catch
        {
            // The watch stays installed for the next message.
        }

        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FreeState(nint userData) => GCHandle.FromIntPtr(userData).Free();
}
