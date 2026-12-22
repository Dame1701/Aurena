// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

// Initialisation and version of the GStreamer library the binding loaded.
internal static class GstNative
{
    // The oldest GStreamer Aurena ships against (the AppImage's Ubuntu 22.04 floor). Calls newer than this are
    // guarded by Version at run time.
    public static readonly Version MinimumSupported = new(1, 20);

    private static readonly Lock InitLock = new();
    private static Version? _version;

    // Safe to call more than once and alongside the old binding's Application.Init: gst_init_check is
    // idempotent, and both bindings resolve the same libgstreamer.
    public static Version Init()
    {
        lock (InitLock)
        {
            if (_version is not null)
            {
                return _version;
            }

            if (gst_init_check(0, 0, out var error) == 0)
            {
                throw GstException.Take(error, "GStreamer failed to initialise");
            }

            gst_version(out var major, out var minor, out var micro, out _);
            return _version = new Version((int)major, (int)minor, (int)micro);
        }
    }

    public static Version Version => _version ?? Init();

    private static readonly Lazy<bool> PbUtils = new(() =>
    {
        gst_pb_utils_init();
        return true;
    });

    // The missing-plugin descriptions come from tables gst_pb_utils_init fills.
    internal static void InitPbUtils() => _ = PbUtils.Value;

    internal static ulong ToClockTime(TimeSpan? timeout)
        => timeout is { } value ? (ulong)value.Ticks * 100 : ulong.MaxValue;

    internal static string? Utf8(nint borrowed) => Marshal.PtrToStringUTF8(borrowed);

    // For a gchar* the caller owns.
    internal static string? TakeUtf8(nint owned)
    {
        if (owned == 0)
        {
            return null;
        }

        var text = Marshal.PtrToStringUTF8(owned);
        g_free(owned);
        return text;
    }
}

/// <summary>Constants of GStreamer's clock, which counts in nanoseconds.</summary>
public static class GstClock
{
    public const ulong Second = 1_000_000_000;
}

/// <summary>A GStreamer call reported failure; the message is GStreamer's own.</summary>
public sealed class GstException(string message) : Exception(message)
{
    // Frees the GError (which may be null) and returns the exception describing it.
    internal static unsafe GstException Take(nint error, string fallback)
    {
        if (error == 0)
        {
            return new GstException(fallback);
        }

        var message = GstNative.Utf8(((GError*)error)->Message) ?? fallback;
        g_error_free(error);
        return new GstException(message);
    }
}
