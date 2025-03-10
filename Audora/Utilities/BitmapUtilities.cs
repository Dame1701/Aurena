// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using Avalonia;
using Avalonia.Media.Imaging;

namespace Audora.Utilities;

internal static class BitmapUtilities
{
    public static Bitmap? CreateFromFile(string filename)
    {
        try
        {
            var bytes = File.ReadAllBytes(filename);

            using var ms = new MemoryStream(bytes);
            var tempBitmap = new Bitmap(ms);
        
            var clonedBitmap = new WriteableBitmap(tempBitmap.PixelSize, tempBitmap.Dpi, tempBitmap.Format);
            using (var ctx = clonedBitmap.Lock())
            {
                tempBitmap.CopyPixels(new PixelRect(0, 0, tempBitmap.PixelSize.Width, tempBitmap.PixelSize.Height),
                    ctx.Address,
                    ctx.RowBytes * tempBitmap.PixelSize.Height,
                    ctx.RowBytes);
            }
            tempBitmap.Dispose();
            return clonedBitmap;
        }
        catch
        {
            return null;
        }
    }
}