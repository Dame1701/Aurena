// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Avalonia;
using Avalonia.Media.Imaging;

namespace MusicPlayer.Extensions;

public static class BitmapExtensions
{
    public static Bitmap CopyFast(this Bitmap original)
    {
        if (original == null)
            throw new ArgumentNullException(nameof(original));

        var pixelSize = original.PixelSize;
        var dpi = original.Dpi;

        var renderTarget = new RenderTargetBitmap(pixelSize, dpi);

        using var ctx = renderTarget.CreateDrawingContext();
        ctx.DrawImage(original, new Rect(0, 0, pixelSize.Width, pixelSize.Height));

        return renderTarget;
    }
}