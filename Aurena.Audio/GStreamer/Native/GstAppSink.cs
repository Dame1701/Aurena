// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

// The appsink half of a pipeline the caller owns. Holds no reference of its own: the element must stay alive
// (in its pipeline) for as long as this is used. Holding none matters for the callback below, whose state
// GStreamer keeps until the element is finalised: a reference held from there would keep it alive for ever.
public sealed unsafe class GstAppSink
{
    private readonly nint _element;

    public GstAppSink(GstElement element) : this(element.Pointer)
    {
    }

    private GstAppSink(nint element) => _element = element;

    public GstSample? TryPullSample(TimeSpan? timeout)
        => GstMiniObjectHandle.TakeFull(gst_app_sink_try_pull_sample(_element, GstNative.ToClockTime(timeout))) is { } sample
            ? new GstSample(sample)
            : null;

    // The callback runs on the streaming thread. Its delegate is rooted by a GCHandle that GStreamer itself
    // frees (through the destroy notify) when the callbacks are replaced or the element is finalised, so the
    // delegate lives exactly as long as GStreamer can call it -- no closure bookkeeping on our side.
    public void SetNewSampleCallback(Func<GstAppSink, GstFlowReturn> onNewSample, Action? onEndOfStream = null)
    {
        var state = GCHandle.Alloc(new CallbackState(new GstAppSink(_element), onNewSample, onEndOfStream));
        var callbacks = new GstAppSinkCallbacks
        {
            NewSample = (nint)(delegate* unmanaged[Cdecl]<nint, nint, GstFlowReturn>)&OnNewSample,
            Eos = onEndOfStream is null ? 0 : (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&OnEndOfStream
        };

        gst_app_sink_set_callbacks(
            _element,
            &callbacks,
            GCHandle.ToIntPtr(state),
            (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FreeState);
    }

    // An exception must not unwind into native code: that kills the process. It becomes a flow error instead,
    // which stops the pipeline with an ERROR message the owner sees on the bus.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static GstFlowReturn OnNewSample(nint appSink, nint userData)
    {
        try
        {
            var state = (CallbackState)GCHandle.FromIntPtr(userData).Target!;
            return state.Callback(state.Sink);
        }
        catch
        {
            return GstFlowReturn.Error;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEndOfStream(nint appSink, nint userData)
    {
        try
        {
            ((CallbackState)GCHandle.FromIntPtr(userData).Target!).EndOfStream?.Invoke();
        }
        catch
        {
            // Nothing to report it to on the streaming thread; the handler logs its own.
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FreeState(nint userData) => GCHandle.FromIntPtr(userData).Free();

    private sealed record CallbackState(GstAppSink Sink, Func<GstAppSink, GstFlowReturn> Callback, Action? EndOfStream);
}

public sealed unsafe class GstSample : IDisposable
{
    private readonly GstMiniObjectHandle handle;

    internal GstSample(GstMiniObjectHandle handle) => this.handle = handle;

    public void Dispose() => handle.Dispose();

    // The sample's caps, with a reference of our own so they may outlive the sample.
    public GstCaps? GetCaps() => GstCaps.Ref(gst_sample_get_caps(handle.Pointer));

    public byte[] ToArray()
    {
        var buffer = gst_sample_get_buffer(handle.Pointer);
        if (buffer == 0)
        {
            return [];
        }

        GstMapInfo map;
        if (gst_buffer_map(buffer, &map, GstMapFlags.Read) == 0)
        {
            throw new GstException("Could not map sample buffer");
        }

        try
        {
            return new ReadOnlySpan<byte>(map.Data, checked((int)map.Size)).ToArray();
        }
        finally
        {
            gst_buffer_unmap(buffer, &map);
        }
    }
}
