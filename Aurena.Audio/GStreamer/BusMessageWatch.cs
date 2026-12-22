// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Gst;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     Delivers a bus's messages to a handler on the GLib loop thread until disposed. Use this instead of
///     <c>AddSignalWatch</c> and the <c>Bus.Message</c> event.
/// </summary>
/// <remarks>
///     <para>
///         The <c>Message</c> event is a GLib signal, and GLibSharp's signal closures are not safe to
///         disconnect while another thread is emitting them. The loop thread holds the closure while it
///         delivers a message. Removing the handler from any other thread then lets the loop thread free
///         the closure as the delivery ends, and both threads run <c>GLib.Signal.ClosureDisposedCB</c> on
///         the same fields at once. The loser throws a <c>NullReferenceException</c> from a native
///         callback, which kills the process. A pipeline posts state changes to its bus as it stops, so
///         tearing one down while its messages are still being delivered is the normal case, not a rare
///         one.
///     </para>
///     <para>
///         A bus watch is a plain GSource callback with no signal closure. Disposing it only removes the
///         source; a delivery already in progress finishes, and the handler must tolerate being called
///         once more after its owner is disposed.
///     </para>
///     <para>
///         Each message is disposed as soon as the handler returns, so a handler must not keep it. A message
///         holds a reference to the element that posted it. On gstreamer-sharp-netcore the wrapper adds a
///         reference of its own, which only a finalizer would otherwise release. Until then the posting
///         element stays alive. If that element is a pipeline, so are its bus and the bus's two file
///         descriptors. On GstSharpBundle the wrapper only borrows the message, so disposing it does nothing.
///     </para>
///     <para>
///         Public because Albums.Plugin's PCM provider watches its playbin's bus the same way.
///     </para>
/// </remarks>
public sealed class BusMessageWatch : IDisposable
{
    private readonly Bus _bus;
    private bool _disposed;

    public BusMessageWatch(Bus bus, Action<Message> onMessage)
    {
        _bus = bus;

        // Returning false would remove the watch, so a handler that throws stops all delivery. Handlers
        // catch their own exceptions; true keeps the watch for the bus's lifetime.
        _bus.AddWatch((_, message) =>
        {
            using (message)
            {
                onMessage(message);
            }

            return true;
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _bus.RemoveWatch();
    }
}
