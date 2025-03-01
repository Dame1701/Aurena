using System;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using System.Globalization;
using System.IO;
using J2N.Collections.Generic;

namespace MusicPlayer.ValueConverters;

public class UriToImageConverter : IValueConverter
{
    // TODO cache all of this in the artwork service and get images at the start perhaps...?
    // Also need to invalidate the cache when images are updated
    // Better still just have an image property on the view model and use that
    private static readonly Dictionary<string, Bitmap> ImageCache = new();
    
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path)
        {
            return null;
        }
        
        if (ImageCache.TryGetValue(path, out var cachedBitmap))
        {
            return cachedBitmap;
        }
        
        try
        {
            var uri = new Uri(path ?? string.Empty).LocalPath;
            if (File.Exists(uri))
            {
                using var stream = File.OpenRead(uri);
                var bitmap = new Bitmap(stream);
                ImageCache.Add(path, bitmap);
            }
        }
        catch (Exception)
        {
            return null;
        }

        return null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
