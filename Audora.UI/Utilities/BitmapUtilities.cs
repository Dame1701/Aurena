// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Media.Imaging;

namespace Audora.UI.Utilities;

public static class BitmapUtilities
{
    // Decode straight to the display width rather than full resolution. Album art is often
    // 1000px+; held at full size it becomes a multi-MB texture the GPU downsamples per frame,
    // which stutters scrolling on low-power GPUs (e.g. the Pi's V3D). All callers are small grid
    // thumbnails, so capping the decode width is a large memory/bandwidth win with no visible loss.
    public static Bitmap? CreateFromFile(string filename, int maxWidth)
    {
        try
        {
            using var stream = File.OpenRead(filename);
            return Bitmap.DecodeToWidth(stream, maxWidth, BitmapInterpolationMode.MediumQuality);
        }
        catch
        {
            return null;
        }
    }
}
