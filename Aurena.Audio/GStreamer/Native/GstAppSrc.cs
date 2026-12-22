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
///     The appsrc half of a pipeline the caller owns, which raw bytes are pushed into. Holds no reference of
///     its own: the element must stay alive (in its pipeline) for as long as this is used, so a pusher running
///     on its own task has to finish before the pipeline is disposed.
/// </summary>
public sealed class GstAppSrc
{
    private readonly nint _element;

    public GstAppSrc(GstElement element) => _element = element.Pointer;

    /// <summary>
    ///     Copies <paramref name="data" /> into a new buffer and queues it. With the element's "block" property
    ///     set, a full queue makes this wait, which is the backpressure that throttles whatever is producing.
    /// </summary>
    public GstFlowReturn PushBuffer(ReadOnlySpan<byte> data) => gst_app_src_push_buffer(_element, NewBuffer(data));

    /// <summary>As <see cref="PushBuffer" />, with the buffer stamped with its place on the timeline.</summary>
    internal unsafe GstFlowReturn PushBuffer(ReadOnlySpan<byte> data, ulong pts, ulong duration, bool discont)
    {
        var buffer = NewBuffer(data);
        var head = (GstBufferHead*)buffer;
        head->Pts = pts;
        head->Duration = duration;
        if (discont)
        {
            gst_buffer_set_flags(buffer, GstBufferFlags.Discont);
        }

        return gst_app_src_push_buffer(_element, buffer);
    }

    /// <summary>
    ///     Calls <paramref name="onNeedData" /> on the streaming thread whenever the queue wants more. The delegate
    ///     is rooted by a GCHandle that GStreamer frees through the destroy notify when the element is finalised.
    /// </summary>
    internal unsafe void SetNeedDataCallback(Action onNeedData)
    {
        var state = GCHandle.Alloc(onNeedData);
        var callbacks = new GstAppSrcCallbacks
        {
            NeedData = (nint)(delegate* unmanaged[Cdecl]<nint, uint, nint, void>)&OnNeedData
        };

        gst_app_src_set_callbacks(
            _element, &callbacks, GCHandle.ToIntPtr(state), (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FreeState);
    }

    // An exception must not unwind into native code: that kills the process. The handler logs its own.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNeedData(nint appSrc, uint length, nint userData)
    {
        try
        {
            ((Action)GCHandle.FromIntPtr(userData).Target!)();
        }
        catch
        {
            // The queue runs dry and the sink waits for the next call.
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FreeState(nint userData) => GCHandle.FromIntPtr(userData).Free();

    private static unsafe nint NewBuffer(ReadOnlySpan<byte> data)
    {
        var buffer = gst_buffer_new_allocate(0, (nuint)data.Length, 0);
        if (buffer == 0)
        {
            throw new GstException("Could not allocate a buffer");
        }

        GstMapInfo map;
        if (gst_buffer_map(buffer, &map, GstMapFlags.Write) == 0)
        {
            gst_mini_object_unref(buffer);
            throw new GstException("Could not map a new buffer");
        }

        data.CopyTo(new Span<byte>(map.Data, data.Length));
        gst_buffer_unmap(buffer, &map);

        // The push takes the buffer whatever it returns.
        return buffer;
    }

    public void EndOfStream() => gst_app_src_end_of_stream(_element);

    /// <summary>
    ///     Pushes everything <paramref name="source" /> yields, then ends the stream: the pump behind both the
    ///     PCM encoder and the PCM loudness analyser. Each read can synthesise the next chunk, so a full queue
    ///     stalls the push, which stalls the read, which stalls the synthesis: a slow consumer throttles the
    ///     source instead of the source racing ahead. The end of stream is signalled however the loop exits.
    /// </summary>
    public async Task PumpAsync(Stream source, CancellationToken cancellationToken)
    {
        var buffer = new byte[16384];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0 || PushBuffer(buffer.AsSpan(0, read)) != GstFlowReturn.Ok)
                {
                    break;
                }
            }
        }
        finally
        {
            EndOfStream();
        }
    }
}
