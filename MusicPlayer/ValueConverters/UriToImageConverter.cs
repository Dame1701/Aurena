// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using System.Globalization;
using System.IO;
using MusicPlayer.Extensions;
using MusicPlayer.Infrastructure.Cache;

namespace MusicPlayer.ValueConverters;

public class UriToImageConverter : IValueConverter
{
    private static readonly ImageCache Cache = new(100);
    
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path)
        {
            return null;
        }

        var bitmap = Cache.Get(path);
        if (bitmap is not null)
        {
            return bitmap.CopyFast();
        }
        
        try
        {
            var uri = new Uri(path).LocalPath;
            if (File.Exists(uri))
            {
                using var stream = File.OpenRead(uri); 
                bitmap = new Bitmap(stream);
                Cache.Add(path, bitmap);
                return bitmap.CopyFast();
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
