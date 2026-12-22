// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstLibraries;

namespace Aurena.Audio.GStreamer.Native;

// The raw GStreamer C API, one declaration per function Aurena calls. Nothing outside Native/ calls these:
// the wrapper types own every reference that comes back and release it exactly once.
//
// Strings in are UTF-8; strings out come back as pointers, because who frees them differs per function.
// gboolean is int. GstClockTime is ulong nanoseconds.
internal static unsafe partial class GstApi
{
    static GstApi() => GstLibraries.Register(typeof(GstApi).Assembly);

    // --- core ---
    [LibraryImport(Gstreamer)] internal static partial int gst_init_check(nint argc, nint argv, out nint error);
    [LibraryImport(Gstreamer)] internal static partial void gst_version(out uint major, out uint minor, out uint micro, out uint nano);
    [LibraryImport(Gstreamer)] internal static partial nint gst_object_ref(nint obj);
    [LibraryImport(Gstreamer)] internal static partial void gst_object_unref(nint obj);
    [LibraryImport(Gstreamer)] internal static partial nint gst_object_ref_sink(nint obj);
    [LibraryImport(Gstreamer)] internal static partial nint gst_mini_object_ref(nint obj);
    [LibraryImport(Gstreamer)] internal static partial void gst_mini_object_unref(nint obj);

    // --- elements, bins, pads ---
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_element_factory_make(string factoryName, string? name);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_parse_launch_full(string description, nint context, GstParseFlags flags, out nint error);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_parse_bin_from_description_full(
        string description, int ghostUnlinkedPads, nint context, GstParseFlags flags, out nint error);
    [LibraryImport(Gstreamer)] internal static partial int gst_bin_add(nint bin, nint element);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_link(nint source, nint destination);
    [LibraryImport(Gstreamer)] internal static partial GstStateChangeReturn gst_element_set_state(nint element, GstState state);
    [LibraryImport(Gstreamer)]
    internal static partial GstStateChangeReturn gst_element_get_state(nint element, out GstState state, out GstState pending, ulong timeout);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_element_get_static_pad(nint element, string name);
    [LibraryImport(Gstreamer)] internal static partial nint gst_element_get_bus(nint element);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_bin_get_by_name(nint bin, string name);
    [LibraryImport(Gstreamer)] internal static partial nint gst_pad_get_current_caps(nint pad);
    [LibraryImport(Gstreamer)] internal static partial nint gst_pad_query_caps(nint pad, nint filter);
    [LibraryImport(Gstreamer)] internal static partial int gst_pad_link(nint source, nint destination);
    [LibraryImport(Gstreamer)] internal static partial int gst_pad_is_linked(nint pad);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_pipeline_new(string? name);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_bin_new(string? name);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_ghost_pad_new(string name, nint target);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_add_pad(nint element, nint pad);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_query_position(nint element, GstFormat format, out long position);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_query_duration(nint element, GstFormat format, out long duration);
    [LibraryImport(Gstreamer)]
    internal static partial int gst_element_seek(
        nint element, double rate, GstFormat format, GstSeekFlags flags,
        GstSeekType startType, long start, GstSeekType stopType, long stop);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void gst_util_set_object_arg(nint obj, string name, string value);

    // --- element factories and the plugin registry ---
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_element_factory_find(string name);
    [LibraryImport(Gstreamer)] internal static partial nint gst_element_factory_list_get_elements(ulong type, uint minRank);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_factory_can_sink_any_caps(nint factory, nint caps);
    [LibraryImport(Gstreamer)] internal static partial void gst_plugin_feature_list_free(nint list);
    [LibraryImport(Gstreamer)] internal static partial nint gst_object_get_name(nint obj);
    [LibraryImport(Gstreamer)] internal static partial uint gst_plugin_feature_get_rank(nint feature);
    [LibraryImport(Gstreamer)] internal static partial void gst_plugin_feature_set_rank(nint feature, uint rank);

    // --- bus and messages ---
    [LibraryImport(Gstreamer)] internal static partial nint gst_bus_timed_pop_filtered(nint bus, ulong timeout, GstMessageType types);
    [LibraryImport(Gstreamer)] internal static partial void gst_message_parse_tag(nint message, out nint tagList);
    [LibraryImport(Gstreamer)] internal static partial void gst_message_parse_error(nint message, out nint error, out nint debug);
    [LibraryImport(Gstreamer)] internal static partial nint gst_message_get_structure(nint message);
    [LibraryImport(Gstreamer)]
    internal static partial void gst_message_parse_state_changed(nint message, out GstState oldState, out GstState newState, out GstState pending);

    // --- caps, structures, tags ---
    [LibraryImport(Gstreamer)] internal static partial uint gst_caps_get_size(nint caps);
    [LibraryImport(Gstreamer)] internal static partial nint gst_caps_get_structure(nint caps, uint index);
    [LibraryImport(Gstreamer)] internal static partial nint gst_structure_get_name(nint structure);
    [LibraryImport(Gstreamer)] internal static partial nint gst_structure_to_string(nint structure);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int gst_structure_get_int(nint structure, string field, out int value);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_structure_get_string(nint structure, string field);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int gst_tag_list_get_string(nint list, string tag, out nint value);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int gst_tag_list_get_double(nint list, string tag, out double value);
    [LibraryImport(Gstreamer, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_caps_from_string(string caps);

    // --- samples and buffers ---
    [LibraryImport(Gstreamer)] internal static partial nint gst_sample_get_buffer(nint sample);
    [LibraryImport(Gstreamer)] internal static partial nint gst_sample_get_caps(nint sample);
    [LibraryImport(Gstreamer)] internal static partial int gst_buffer_map(nint buffer, GstMapInfo* info, GstMapFlags flags);
    [LibraryImport(Gstreamer)] internal static partial void gst_buffer_unmap(nint buffer, GstMapInfo* info);
    [LibraryImport(Gstreamer)] internal static partial nint gst_buffer_new_allocate(nint allocator, nuint size, nint allocationParams);

    // --- app ---
    [LibraryImport(App)] internal static partial nint gst_app_sink_try_pull_sample(nint appSink, ulong timeout);
    [LibraryImport(App)]
    internal static partial void gst_app_sink_set_callbacks(nint appSink, GstAppSinkCallbacks* callbacks, nint userData, nint notify);

    [LibraryImport(App)] internal static partial GstFlowReturn gst_app_src_push_buffer(nint appSrc, nint buffer);
    [LibraryImport(App)] internal static partial GstFlowReturn gst_app_src_end_of_stream(nint appSrc);

    // --- pbutils ---
    [LibraryImport(PbUtils)] internal static partial nint gst_discoverer_new(ulong timeout, out nint error);
    [LibraryImport(PbUtils, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint gst_discoverer_discover_uri(nint discoverer, string uri, out nint error);
    [LibraryImport(PbUtils)] internal static partial GstDiscovererResult gst_discoverer_info_get_result(nint info);
    [LibraryImport(PbUtils)] internal static partial ulong gst_discoverer_info_get_duration(nint info);
    [LibraryImport(PbUtils)] internal static partial nint gst_discoverer_info_get_audio_streams(nint info);
    [LibraryImport(PbUtils)] internal static partial nint gst_discoverer_info_get_container_streams(nint info);
    [LibraryImport(PbUtils)] internal static partial void gst_discoverer_stream_info_list_free(nint list);
    [LibraryImport(PbUtils)] internal static partial nint gst_discoverer_stream_info_get_caps(nint info);
    [LibraryImport(PbUtils)] internal static partial uint gst_discoverer_audio_info_get_channels(nint info);
    [LibraryImport(PbUtils)] internal static partial uint gst_discoverer_audio_info_get_sample_rate(nint info);
    [LibraryImport(PbUtils)] internal static partial uint gst_discoverer_audio_info_get_depth(nint info);
    [LibraryImport(PbUtils)] internal static partial uint gst_discoverer_audio_info_get_bitrate(nint info);
    [LibraryImport(PbUtils)] internal static partial uint gst_discoverer_audio_info_get_max_bitrate(nint info);

    // --- GObject / GLib ---
    [LibraryImport(GObject)] internal static partial nint g_object_ref(nint obj);
    [LibraryImport(GObject)] internal static partial void g_object_unref(nint obj);
    [LibraryImport(GObject)] internal static partial int g_object_is_floating(nint obj);
    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint g_object_class_find_property(nint objectClass, string name);
    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial ulong g_signal_connect_data(nint instance, string signal, nint handler, nint data, nint destroyNotify, int flags);
    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint g_type_from_name(string name);
    [LibraryImport(GObject)] internal static partial GValue* g_value_init(GValue* value, nuint type);
    [LibraryImport(GObject)] internal static partial void g_value_set_object(GValue* value, nint obj);
    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void g_value_set_string(GValue* value, string text);
    [LibraryImport(GObject)] internal static partial void g_value_unset(GValue* value);
    [LibraryImport(GObject, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void g_object_set_property(nint obj, string name, GValue* value);
    [LibraryImport(GLibName)] internal static partial void g_free(nint memory);
    [LibraryImport(GLibName)] internal static partial void g_error_free(nint error);

    // --- playback: rebuilding a chain, flushing, seeking ---
    [LibraryImport(Gstreamer)] internal static partial int gst_bin_remove(nint bin, nint element);
    [LibraryImport(Gstreamer)] internal static partial void gst_element_unlink(nint source, nint destination);
    [LibraryImport(Gstreamer)] internal static partial int gst_element_send_event(nint element, nint gstEvent);
    [LibraryImport(Gstreamer)] internal static partial nint gst_event_new_flush_start();
    [LibraryImport(Gstreamer)] internal static partial nint gst_event_new_flush_stop(int resetTime);
    [LibraryImport(Gstreamer)]
    internal static partial int gst_element_seek_simple(nint element, GstFormat format, GstSeekFlags flags, long position);
    [LibraryImport(Gstreamer)] internal static partial void gst_message_parse_warning(nint message, out nint error, out nint debug);
    [LibraryImport(Gstreamer)] internal static partial int gst_buffer_set_flags(nint buffer, GstBufferFlags flags);

    // --- playback: callbacks ---
    [LibraryImport(Gstreamer)] internal static partial nint gst_bus_create_watch(nint bus);
    [LibraryImport(Gstreamer)]
    internal static partial ulong gst_pad_add_probe(nint pad, GstPadProbeType mask, nint callback, nint userData, nint destroyData);
    [LibraryImport(Gstreamer)] internal static partial void gst_pad_remove_probe(nint pad, ulong id);
    [LibraryImport(Gstreamer)] internal static partial nint gst_pad_probe_info_get_buffer(nint info);
    [LibraryImport(App)]
    internal static partial void gst_app_src_set_callbacks(nint appSrc, GstAppSrcCallbacks* callbacks, nint userData, nint notify);
    [LibraryImport(PbUtils)] internal static partial void gst_pb_utils_init();
    [LibraryImport(PbUtils)] internal static partial int gst_is_missing_plugin_message(nint message);
    [LibraryImport(PbUtils)] internal static partial nint gst_missing_plugin_message_get_description(nint message);
    [LibraryImport(GLibName)] internal static partial void g_source_set_callback(nint source, nint func, nint data, nint notify);
    [LibraryImport(GLibName)] internal static partial uint g_source_attach(nint source, nint context);
    [LibraryImport(GLibName)] internal static partial void g_source_destroy(nint source);
    [LibraryImport(GLibName)] internal static partial void g_source_unref(nint source);
    [LibraryImport(GLibName)] internal static partial nint g_main_loop_new(nint context, int isRunning);
    [LibraryImport(GLibName)] internal static partial void g_main_loop_run(nint loop);
    [LibraryImport(GLibName)] internal static partial void g_main_loop_quit(nint loop);
    [LibraryImport(GLibName)] internal static partial void g_main_loop_unref(nint loop);
}
