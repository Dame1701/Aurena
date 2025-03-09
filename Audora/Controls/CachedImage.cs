// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Diagnostics;
using Audora.Cache;
using Avalonia.Controls;
using Avalonia;

namespace Audora.Controls;

public class CachedImage : Image
{
    private static int InstanceCount = 0;
    
    public static readonly StyledProperty<string?> ImageUriProperty =
        AvaloniaProperty.Register<CachedImage, string?>(nameof(ImageUri));

    public string? ImageUri
    {
        get => GetValue(ImageUriProperty);
        set => SetValue(ImageUriProperty, value);
    }

    public CachedImage()
    {
        InstanceCount++;
        Debug.WriteLine($"Cached image count: {InstanceCount}");
        PropertyChanged += OnImageUriChanged;
    }

    private void OnImageUriChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ImageUriProperty)
        {
            return;
        }

        if (e.OldValue is string uri)
        {
            ImageCache.RemoveImageFromCache(uri);
        }
    }
}