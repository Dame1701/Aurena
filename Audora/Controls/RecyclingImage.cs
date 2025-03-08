// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Cache;
using Avalonia.Controls;
using Avalonia;

namespace Audora.Controls;

public class RecyclingImage : Image
{
    public static readonly StyledProperty<string?> ImageUriProperty =
        AvaloniaProperty.Register<RecyclingImage, string?>(nameof(ImageUri));

    public string? ImageUri
    {
        get => GetValue(ImageUriProperty);
        set => SetValue(ImageUriProperty, value);
    }

    public RecyclingImage()
    {
        PropertyChanged += OnSourceChanged;
    }

    private void OnSourceChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != SourceProperty)
        {
            return;
        }

        if (ImageUri is not null)
        {
            ImageCache.RemoveImageFromCache(ImageUri);
        }
    }
}