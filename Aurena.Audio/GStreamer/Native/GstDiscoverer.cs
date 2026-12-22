// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>A GstDiscoverer, which opens a file to report what it contains.</summary>
public sealed class GstDiscoverer : IDisposable
{
    private readonly GObjectHandle _handle;

    private GstDiscoverer(GObjectHandle handle) => _handle = handle;

    public static GstDiscoverer Create(TimeSpan timeout)
    {
        var discoverer = gst_discoverer_new(GstNative.ToClockTime(timeout), out var error);
        return discoverer == 0
            ? throw GstException.Take(error, "Could not create a discoverer")
            : new GstDiscoverer(GObjectHandle.TakeFull(discoverer)!);
    }

    public void Dispose() => _handle.Dispose();

    /// <summary>
    ///     Synchronous: opens and prerolls the URI. A failed discovery still returns its info, whose result says
    ///     why; only a discovery that produced nothing at all throws.
    /// </summary>
    public GstDiscovererInfo DiscoverUri(string uri)
    {
        var info = gst_discoverer_discover_uri(_handle.Pointer, uri, out var error);
        if (info == 0)
        {
            throw GstException.Take(error, $"Could not discover {uri}");
        }

        if (error != 0)
        {
            GstException.Take(error, string.Empty);
        }

        return new GstDiscovererInfo(GObjectHandle.TakeFull(info)!);
    }
}

public sealed class GstDiscovererInfo : IDisposable
{
    private readonly GObjectHandle _handle;

    internal GstDiscovererInfo(GObjectHandle handle) => _handle = handle;

    public GstDiscovererResult Result => gst_discoverer_info_get_result(_handle.Pointer);

    /// <summary>Nanoseconds.</summary>
    public ulong Duration => gst_discoverer_info_get_duration(_handle.Pointer);

    public void Dispose() => _handle.Dispose();

    public GstDiscovererAudioInfo? FirstAudioStream()
        => First(gst_discoverer_info_get_audio_streams(_handle.Pointer)) is { } handle ? new GstDiscovererAudioInfo(handle) : null;

    public GstDiscovererStreamInfo? FirstContainerStream()
        => First(gst_discoverer_info_get_container_streams(_handle.Pointer)) is { } handle ? new GstDiscovererStreamInfo(handle) : null;

    // The list and every stream in it arrive transfer-full. Takes a reference of our own on the first stream,
    // then frees the list along with the references it held.
    private static unsafe GObjectHandle? First(nint list)
    {
        if (list == 0)
        {
            return null;
        }

        var first = GObjectHandle.Ref(((GList*)list)->Data);
        gst_discoverer_stream_info_list_free(list);
        return first;
    }
}

public class GstDiscovererStreamInfo : IDisposable
{
    internal GstDiscovererStreamInfo(GObjectHandle handle) => Handle = handle;

    private protected GObjectHandle Handle { get; }

    public void Dispose() => Handle.Dispose();

    /// <summary>The stream's caps, ours to dispose.</summary>
    public GstCaps? GetCaps() => GstCaps.TakeFull(gst_discoverer_stream_info_get_caps(Handle.Pointer));
}

public sealed class GstDiscovererAudioInfo : GstDiscovererStreamInfo
{
    internal GstDiscovererAudioInfo(GObjectHandle handle) : base(handle)
    {
    }

    public int Channels => (int)gst_discoverer_audio_info_get_channels(Handle.Pointer);

    public int SampleRate => (int)gst_discoverer_audio_info_get_sample_rate(Handle.Pointer);

    public int Depth => (int)gst_discoverer_audio_info_get_depth(Handle.Pointer);

    /// <summary>Bits per second; zero when the stream reports none.</summary>
    public uint Bitrate => gst_discoverer_audio_info_get_bitrate(Handle.Pointer);

    public uint MaxBitrate => gst_discoverer_audio_info_get_max_bitrate(Handle.Pointer);
}
