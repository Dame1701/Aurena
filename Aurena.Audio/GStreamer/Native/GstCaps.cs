// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>A reference to a GstCaps, released on Dispose.</summary>
public sealed class GstCaps : IDisposable
{
    private readonly GstMiniObjectHandle _handle;

    private GstCaps(GstMiniObjectHandle handle) => _handle = handle;

    public int Size => (int)gst_caps_get_size(_handle.Pointer);

    public void Dispose() => _handle.Dispose();

    internal nint Pointer => _handle.Pointer;

    /// <summary>Caps parsed from their text form, e.g. <c>audio/mpeg, mpegversion=(int)1</c>.</summary>
    public static GstCaps Parse(string caps)
    {
        GstNative.Init();
        return TakeFull(gst_caps_from_string(caps)) ?? throw new GstException($"Not valid caps: {caps}");
    }

    internal static GstCaps? TakeFull(nint caps) => GstMiniObjectHandle.TakeFull(caps) is { } handle ? new GstCaps(handle) : null;

    internal static GstCaps? Ref(nint borrowed) => GstMiniObjectHandle.Ref(borrowed) is { } handle ? new GstCaps(handle) : null;

    /// <summary>
    ///     The structure points into these caps, so it is a ref struct: it cannot be stored, and the compiler keeps
    ///     it on the stack of a caller that still holds the caps.
    /// </summary>
    public bool TryGetStructure(int index, out GstStructure structure)
    {
        if (index < 0 || index >= Size)
        {
            structure = default;
            return false;
        }

        structure = new GstStructure(gst_caps_get_structure(_handle.Pointer, (uint)index));
        return true;
    }
}

/// <summary>A structure borrowed from the caps that hold it; valid only while those caps are.</summary>
public readonly ref struct GstStructure
{
    private readonly nint _structure;

    internal GstStructure(nint structure) => _structure = structure;

    public string Name => GstNative.Utf8(gst_structure_get_name(_structure)) ?? string.Empty;

    public bool TryGetInt(string field, out int value) => gst_structure_get_int(_structure, field, out value) != 0;

    public string? GetString(string field) => GstNative.Utf8(gst_structure_get_string(_structure, field));
}

/// <summary>Reads a GstTagList owned by someone else, valid only while its owner holds it.</summary>
public readonly ref struct GstTagListView
{
    public const string AudioCodec = "audio-codec";
    public const string ContainerFormat = "container-format";

    private readonly nint _tagList;

    private GstTagListView(nint tagList) => _tagList = tagList;

    /// <summary>
    ///     Reads a tag list the old gstreamer-sharp binding owns, through its raw handle. A bridge for the
    ///     migration only: it goes once its callers' pipelines are on this binding.
    /// </summary>
    public static GstTagListView Borrow(nint tagList) => new(tagList);

    public bool TryGetString(string tag, out string? value)
    {
        if (_tagList == 0 || gst_tag_list_get_string(_tagList, tag, out var owned) == 0)
        {
            value = null;
            return false;
        }

        value = GstNative.TakeUtf8(owned);
        return value is not null;
    }
}

/// <summary>A tag list we hold a reference to, as a tag message hands over.</summary>
public sealed class GstTagList : IDisposable
{
    private readonly GstMiniObjectHandle handle;

    internal GstTagList(GstMiniObjectHandle handle) => this.handle = handle;

    public GstTagListView View => GstTagListView.Borrow(handle.Pointer);

    public bool TryGetDouble(string tag, out double value) => gst_tag_list_get_double(handle.Pointer, tag, out value) != 0;

    public void Dispose() => handle.Dispose();
}
