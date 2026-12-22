// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

// A reference to an element factory in the plugin registry: what decodebin ranks and picks from. Only the
// registry reads Mp3DecoderHardening needs: find by name, list by class, read and set a rank, ask what a
// factory accepts.
internal sealed class GstElementFactory : IDisposable
{
    private readonly GstObjectHandle _handle;

    private GstElementFactory(GstObjectHandle handle) => _handle = handle;

    public string Name => GstNative.TakeUtf8(gst_object_get_name(_handle.Pointer)) ?? string.Empty;

    // The rank is process-local: setting it never touches the registry cache on disk.
    public uint Rank
    {
        get => gst_plugin_feature_get_rank(_handle.Pointer);
        set => gst_plugin_feature_set_rank(_handle.Pointer, value);
    }

    public void Dispose() => _handle.Dispose();

    public static GstElementFactory? Find(string name)
    {
        GstNative.Init();
        return GstObjectHandle.TakeFull(gst_element_factory_find(name)) is { } handle ? new GstElementFactory(handle) : null;
    }

    /// <summary>
    ///     Every factory whose type has all the bits of <paramref name="type" /> set and whose rank is at least
    ///     <paramref name="minRank" />. Each is ours to dispose.
    /// </summary>
    public static unsafe List<GstElementFactory> List(ulong type, uint minRank)
    {
        GstNative.Init();
        var list = gst_element_factory_list_get_elements(type, minRank);
        var factories = new List<GstElementFactory>();

        // The list holds a reference per factory; take our own, then let GStreamer release its.
        for (var node = (GList*)list; node != null; node = (GList*)node->Next)
        {
            factories.Add(new GstElementFactory(GstObjectHandle.Ref(node->Data)!));
        }

        gst_plugin_feature_list_free(list);
        return factories;
    }

    public bool CanSinkAnyCaps(GstCaps caps) => gst_element_factory_can_sink_any_caps(_handle.Pointer, caps.Pointer) != 0;
}
