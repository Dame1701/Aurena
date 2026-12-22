// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

// A reference to a GstElement (a bin or pipeline included). Dispose releases our reference only; a pipeline
// must be set to Null first, as GStreamer requires of the last reference to a running pipeline.
internal sealed class GstElement : IDisposable
{
    private readonly GstObjectHandle _handle;

    private GstElement(GstObjectHandle handle) => _handle = handle;

    internal nint Pointer => _handle.Pointer;

    public void Dispose() => _handle.Dispose();

    public static GstElement? Make(string factory, string? name = null)
        => GstObjectHandle.TakeFloating(gst_element_factory_make(factory, name)) is { } handle ? new GstElement(handle) : null;

    // Any error fails the parse: with FatalErrors GStreamer returns no partial pipeline to clean up.
    public static GstElement ParseLaunch(string description)
        => Parsed(gst_parse_launch_full(description, 0, GstParseFlags.FatalErrors, out var error), error, description);

    // A bin of the described elements, with ghost pads for whatever is left unlinked at either end, so it can
    // be linked into a pipeline like a single element.
    public static GstElement ParseBin(string description)
        => Parsed(gst_parse_bin_from_description_full(description, 1, 0, GstParseFlags.FatalErrors, out var error), error, description);

    private static GstElement Parsed(nint element, nint error, string description)
    {
        if (element == 0 || error != 0)
        {
            GstObjectHandle.TakeFloating(element)?.Dispose();
            throw GstException.Take(error, $"Could not build: {description}");
        }

        return new GstElement(GstObjectHandle.TakeFloating(element)!);
    }

    // An element the old gstreamer-sharp binding owns, with a reference of our own. A bridge for the migration
    // only: it goes once nothing builds elements with that binding.
    public static GstElement Borrow(nint element)
        => new(GstObjectHandle.Ref(element) ?? throw new ArgumentException("Null element", nameof(element)));

    // The bin takes its own reference; ours is unaffected.
    public void Add(GstElement child)
    {
        if (gst_bin_add(Pointer, child.Pointer) == 0)
        {
            throw new GstException("Could not add element to bin");
        }
    }

    public void Link(GstElement destination)
    {
        if (gst_element_link(Pointer, destination.Pointer) == 0)
        {
            throw new GstException("Could not link elements");
        }
    }

    public GstElement? GetByName(string name)
        => GstObjectHandle.TakeFull(gst_bin_get_by_name(Pointer, name)) is { } handle ? new GstElement(handle) : null;

    public GstStateChangeReturn SetState(GstState state) => gst_element_set_state(Pointer, state);

    // Blocks up to the timeout (forever when null) for an asynchronous state change to finish.
    public GstStateChangeReturn GetState(out GstState state, TimeSpan? timeout)
        => gst_element_get_state(Pointer, out state, out _, GstNative.ToClockTime(timeout));

    public GstPad? GetStaticPad(string name) => GstPad.TakeFull(gst_element_get_static_pad(Pointer, name));

    public GstBus GetBus() => new(GstObjectHandle.TakeFull(gst_element_get_bus(Pointer))
                                  ?? throw new InvalidOperationException("Element has no bus"));
}

// A reference to a GstBus, read by polling: no watch, no signal, no GLib loop.
internal sealed class GstBus(GstObjectHandle handle) : IDisposable
{
    public void Dispose() => handle.Dispose();

    public GstMessage? TimedPop(TimeSpan? timeout, GstMessageType types)
        => GstMiniObjectHandle.TakeFull(gst_bus_timed_pop_filtered(handle.Pointer, GstNative.ToClockTime(timeout), types)) is { } message
            ? new GstMessage(message)
            : null;
}

internal sealed unsafe class GstMessage(GstMiniObjectHandle handle) : IDisposable
{
    public GstMessageType Type => ((GstMessageHead*)handle.Pointer)->Type;

    public void Dispose() => handle.Dispose();

    public GstTagList ParseTag()
    {
        gst_message_parse_tag(handle.Pointer, out var tags);
        return new GstTagList(GstMiniObjectHandle.TakeFull(tags)!);
    }

    public string ParseError()
    {
        gst_message_parse_error(handle.Pointer, out var error, out var debug);
        GstNative.TakeUtf8(debug);
        return GstException.Take(error, "Unknown GStreamer error").Message;
    }

    public (GstState Old, GstState New) ParseStateChanged()
    {
        gst_message_parse_state_changed(handle.Pointer, out var oldState, out var newState, out _);
        return (oldState, newState);
    }
}
