// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>
///     A reference to a GstElement (a bin or pipeline included). Dispose releases our reference only; a pipeline
///     must be set to Null first, as GStreamer requires of the last reference to a running pipeline (see
///     <see cref="GstPipeline" />, which does it).
/// </summary>
public sealed unsafe class GstElement : IDisposable
{
    private readonly GstObjectHandle _handle;

    private GstElement(GstObjectHandle handle) => _handle = handle;

    internal nint Pointer => _handle.Pointer;

    public void Dispose() => _handle.Dispose();

    /// <summary>The element, or null when no installed plugin provides <paramref name="factory" />.</summary>
    public static GstElement? Make(string factory, string? name = null)
    {
        GstNative.Init();
        return GstObjectHandle.TakeFloating(gst_element_factory_make(factory, name)) is { } handle ? new GstElement(handle) : null;
    }

    /// <summary>As <see cref="Make" />, but a missing factory is an error that names it.</summary>
    public static GstElement MakeRequired(string factory, string? name = null)
        => Make(factory, name) ?? throw new InvalidOperationException($"GStreamer element '{factory}' not found.");

    /// <summary>Whether an installed plugin provides <paramref name="factory" />.</summary>
    public static bool IsAvailable(string factory)
    {
        using var found = GstElementFactory.Find(factory);
        return found is not null;
    }

    // Any error fails the parse: with FatalErrors GStreamer returns no partial pipeline to clean up.
    public static GstElement ParseLaunch(string description)
    {
        GstNative.Init();
        return Parsed(gst_parse_launch_full(description, 0, GstParseFlags.FatalErrors, out var error), error, description);
    }

    // A bin of the described elements, with ghost pads for whatever is left unlinked at either end, so it can
    // be linked into a pipeline like a single element.
    public static GstElement ParseBin(string description)
    {
        GstNative.Init();
        return Parsed(gst_parse_bin_from_description_full(description, 1, 0, GstParseFlags.FatalErrors, out var error), error, description);
    }

    /// <summary>
    ///     A bin of <paramref name="chain" /> linked in order, whose "sink" and "src" ghost pads are the first
    ///     element's sink and the last element's source, so the bin links into a pipeline like one element.
    ///     The bin takes its own references; the caller's are released here.
    /// </summary>
    public static GstElement LinkedBin(string name, params GstElement[] chain)
    {
        var bin = GstObjectHandle.TakeFloating(gst_bin_new(name)) is { } handle
            ? new GstElement(handle)
            : throw new GstException("Could not create a bin");

        foreach (var element in chain)
        {
            bin.Add(element);
        }

        for (var i = 1; i < chain.Length; i++)
        {
            chain[i - 1].Link(chain[i]);
        }

        bin.AddGhostPad("sink", chain[0]);
        bin.AddGhostPad("src", chain[^1]);

        foreach (var element in chain)
        {
            element.Dispose();
        }

        return bin;
    }

    private static GstElement Parsed(nint element, nint error, string description)
    {
        if (element == 0 || error != 0)
        {
            GstObjectHandle.TakeFloating(element)?.Dispose();
            throw GstException.Take(error, $"Could not build: {description}");
        }

        return new GstElement(GstObjectHandle.TakeFloating(element)!);
    }

    internal static GstElement NewPipeline(string name)
        => new(GstObjectHandle.TakeFloating(gst_pipeline_new(name)) ?? throw new GstException("Could not create a pipeline"));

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

    public void Unlink(GstElement destination) => gst_element_unlink(Pointer, destination.Pointer);

    // The bin drops its reference; the caller's is unaffected and still theirs to release.
    internal void Remove(GstElement child)
    {
        if (gst_bin_remove(Pointer, child.Pointer) == 0)
        {
            throw new GstException("Could not remove element from bin");
        }
    }

    // Throws away everything queued downstream and resets the running time to zero.
    internal void Flush()
    {
        gst_element_send_event(Pointer, gst_event_new_flush_start());
        gst_element_send_event(Pointer, gst_event_new_flush_stop(1));
    }

    /// <summary>A flushing, accurate seek to <paramref name="nanoseconds" /> that plays on to the end.</summary>
    public bool Seek(long nanoseconds)
        => gst_element_seek_simple(Pointer, GstFormat.Time, GstSeekFlags.Flush | GstSeekFlags.Accurate, nanoseconds) != 0;

    // Exposes the target element's static pad (sink or src) as a pad of this bin.
    private void AddGhostPad(string name, GstElement target)
    {
        using var targetPad = target.GetStaticPad(name) ?? throw new GstException($"Element has no '{name}' pad");
        var ghost = gst_ghost_pad_new(name, targetPad.Pointer);
        if (ghost == 0 || gst_element_add_pad(Pointer, ghost) == 0)
        {
            throw new GstException($"Could not add the '{name}' ghost pad");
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

    /// <summary>The playback position in nanoseconds, or null when the element cannot say yet.</summary>
    public long? QueryPosition() => gst_element_query_position(Pointer, GstFormat.Time, out var position) != 0 ? position : null;

    /// <summary>The duration in nanoseconds, or null when it is not yet known.</summary>
    public long? QueryDuration() => gst_element_query_duration(Pointer, GstFormat.Time, out var duration) != 0 ? duration : null;

    /// <summary>
    ///     A flushing, accurate seek that plays <paramref name="startNanoseconds" /> to
    ///     <paramref name="stopNanoseconds" /> and then ends the stream. False when the pipeline refused it.
    /// </summary>
    public bool SeekSegment(long startNanoseconds, long stopNanoseconds)
        => gst_element_seek(
               Pointer, 1.0, GstFormat.Time, GstSeekFlags.Flush | GstSeekFlags.Accurate,
               GstSeekType.Set, startNanoseconds, GstSeekType.Set, stopNanoseconds) != 0;

    /// <summary>
    ///     Sets a property by its C# value; GStreamer converts it to the property's own type, so an enum
    ///     property takes its integer value or nick. Supports bool, int, uint, float, double, string, and an
    ///     element (for properties such as playbin's "audio-sink").
    /// </summary>
    public object this[string property]
    {
        set
        {
            RequireProperty(property);
            switch (value)
            {
                case GstElement element:
                    SetObject(property, element);
                    break;
                case bool flag:
                    gst_util_set_object_arg(Pointer, property, flag ? "true" : "false");
                    break;
                case Enum choice:
                    gst_util_set_object_arg(Pointer, property, Convert.ToInt64(choice, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                    break;
                case IFormattable number:
                    gst_util_set_object_arg(Pointer, property, number.ToString(null, CultureInfo.InvariantCulture));
                    break;
                case string text:
                    gst_util_set_object_arg(Pointer, property, text);
                    break;
                default:
                    throw new ArgumentException($"Cannot set a '{property}' property from {value.GetType().Name}", nameof(value));
            }
        }
    }

    /// <summary>
    ///     Sets a string property to exactly <paramref name="value" />, for a file name or URI. The indexer
    ///     parses text the way gst-launch does, which would read a name that starts with a quote, or is
    ///     "NULL", as something other than itself.
    /// </summary>
    public void SetText(string property, string value)
    {
        RequireProperty(property);
        GValue gvalue = default;
        g_value_init(&gvalue, g_type_from_name("gchararray"));
        try
        {
            g_value_set_string(&gvalue, value);
            g_object_set_property(Pointer, property, &gvalue);
        }
        finally
        {
            g_value_unset(&gvalue);
        }
    }

    // GStreamer only logs a warning for a property that does not exist, which would leave an encoder quietly
    // unconfigured; this makes it the error it is. The class pointer is the first field of every GObject.
    private void RequireProperty(string property)
    {
        if (g_object_class_find_property(*(nint*)Pointer, property) == 0)
        {
            throw new GstException($"The element has no property '{property}'");
        }
    }

    // An object-valued property has no string form, so it goes through a GValue holding the object.
    private void SetObject(string property, GstElement element)
    {
        GValue value = default;
        g_value_init(&value, g_type_from_name("GstElement"));
        try
        {
            g_value_set_object(&value, element.Pointer);
            g_object_set_property(Pointer, property, &value);
        }
        finally
        {
            g_value_unset(&value);
        }
    }

    /// <summary>
    ///     Links each audio pad this (decodebin-style) element exposes to <paramref name="target" />'s sink pad,
    ///     unless that is already linked: the dynamic pad a demuxer or decodebin offers only once it has seen
    ///     the stream. Holds no reference to the target, which must stay in the same pipeline.
    /// </summary>
    public void LinkAudioPadsTo(GstElement target)
        => g_signal_connect_data(
            Pointer, "pad-added", (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, void>)&OnPadAdded, target.Pointer, 0, 0);

    // Runs on a streaming thread, so nothing may throw into native code.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPadAdded(nint element, nint pad, nint target)
    {
        try
        {
            var current = gst_pad_get_current_caps(pad);
            using var caps = GstCaps.TakeFull(current != 0 ? current : gst_pad_query_caps(pad, 0));
            if (caps is null || !caps.TryGetStructure(0, out var structure) || !structure.Name.StartsWith("audio/", StringComparison.Ordinal))
            {
                return;
            }

            var sink = gst_element_get_static_pad(target, "sink");
            if (sink == 0)
            {
                return;
            }

            try
            {
                if (gst_pad_is_linked(sink) == 0)
                {
                    gst_pad_link(pad, sink);
                }
            }
            finally
            {
                gst_object_unref(sink);
            }
        }
        catch
        {
            // The pad stays unlinked and the pipeline reports it by stalling or erroring.
        }
    }
}

// A reference to a GstBus, read either by polling or through a watch on the GLib loop.
public sealed class GstBus : IDisposable
{
    private readonly GstObjectHandle _handle;

    internal GstBus(GstObjectHandle handle) => _handle = handle;

    public void Dispose() => _handle.Dispose();

    /// <summary>Delivers this bus's messages to <paramref name="onMessage" /> on the GLib loop until disposed.</summary>
    public GstBusWatch Watch(Action<GstMessage> onMessage) => new(_handle.Pointer, onMessage);

    public GstMessage? TimedPop(TimeSpan? timeout, GstMessageType types)
        => GstMiniObjectHandle.TakeFull(gst_bus_timed_pop_filtered(_handle.Pointer, GstNative.ToClockTime(timeout), types)) is { } message
            ? new GstMessage(message)
            : null;
}

public sealed unsafe class GstMessage : IDisposable
{
    private readonly GstMiniObjectHandle handle;

    internal GstMessage(GstMiniObjectHandle handle) => this.handle = handle;

    public GstMessageType Type => Head->Type;

    private GstMessageHead* Head => (GstMessageHead*)handle.Pointer;

    // A message GStreamer lends to a callback, with a reference of our own so it is released the same way.
    internal static GstMessage Borrow(nint message) => new(GstMiniObjectHandle.Ref(message)!);

    public bool IsFrom(GstPipeline pipeline) => Head->Source == pipeline.Pointer;

    public string ParseWarning(out string? debugText)
    {
        gst_message_parse_warning(handle.Pointer, out var error, out var debug);
        debugText = GstNative.TakeUtf8(debug);
        return GstException.Take(error, "Unknown GStreamer warning").Message;
    }

    /// <summary>
    ///     The missing plugin a decodebin is reporting, in GStreamer's own words ("Wavpack decoder"), or null when
    ///     this is not a missing-plugin message.
    /// </summary>
    public string? MissingPluginDescription()
    {
        GstNative.InitPbUtils();
        return Type == GstMessageType.Element && gst_is_missing_plugin_message(handle.Pointer) != 0
            ? GstNative.TakeUtf8(gst_missing_plugin_message_get_description(handle.Pointer))
            : null;
    }

    public void Dispose() => handle.Dispose();

    // The message's structure in GStreamer's serialised form ("spectrum, magnitude=(float){ ... }"), or null
    // when the message carries none.
    internal string? StructureText()
        => gst_message_get_structure(handle.Pointer) is var structure and not 0
            ? GstNative.TakeUtf8(gst_structure_to_string(structure))
            : null;

    public GstTagList ParseTag()
    {
        gst_message_parse_tag(handle.Pointer, out var tags);
        return new GstTagList(GstMiniObjectHandle.TakeFull(tags)!);
    }

    public string ParseError() => ParseError(out _);

    // The debug text is GStreamer's own detail for the log; the returned message is the one to show.
    public string ParseError(out string? debugText)
    {
        gst_message_parse_error(handle.Pointer, out var error, out var debug);
        debugText = GstNative.TakeUtf8(debug);
        return GstException.Take(error, "Unknown GStreamer error").Message;
    }

    public (GstState Old, GstState New) ParseStateChanged()
    {
        gst_message_parse_state_changed(handle.Pointer, out var oldState, out var newState, out _);
        return (oldState, newState);
    }
}
