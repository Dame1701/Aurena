// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Gst;

namespace Audora.Infrastructure.Services;

internal static class GStreamerElementExtensions
{
    public static void TrySet(this Element? element, string property, object value)
    {
        if (element == null)
        {
            return;
        }

        try
        {
            element[property] = value;
        }
        catch
        {
            // GStreamer property sets can throw if the pipeline is in a transient state.
        }
    }

    public static void TryApplyVolume(this Element? element, double userVolume, bool isMuted)
    {
        element.TrySet("volume", isMuted ? 0.0 : userVolume);
        element.TrySet("mute", isMuted);
    }
}
