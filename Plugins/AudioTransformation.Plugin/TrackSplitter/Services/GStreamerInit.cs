// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Application = Gst.Application;

namespace AudioTransformation.Plugin.TrackSplitter.Services;

/// <summary>
///     Ensures GStreamer is initialised exactly once per process.
///     <c>gst_init</c> must not be called more than once; this guard is shared
///     across all services that use GStreamer so there is a single call site.
/// </summary>
internal static class GStreamerInit
{
    private static int _initialized;

    public static void EnsureInitialized()
    {
        if (Interlocked.CompareExchange(ref _initialized, 1, 0) == 0)
        {
            Application.Init();
        }
    }
}