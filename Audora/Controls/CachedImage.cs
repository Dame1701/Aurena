// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Cache;
using Audora.Core.TypedIds;
using Avalonia.Controls;
using Avalonia;
using Avalonia.Threading;

namespace Audora.Controls;

public class CachedImage : Image
{
    public static readonly StyledProperty<AlbumId> AlbumIdProperty =
        AvaloniaProperty.Register<CachedImage, AlbumId>(nameof(AlbumId));

    public static readonly StyledProperty<IAlbumArtworkCacheService> AlbumArtworkCacheProperty =
        AvaloniaProperty.Register<CachedImage, IAlbumArtworkCacheService>(nameof(AlbumArtworkCache));

    public IAlbumArtworkCacheService AlbumArtworkCache
    {
        get => GetValue(AlbumArtworkCacheProperty);
        set => SetValue(AlbumArtworkCacheProperty, value);
    }

    public AlbumId AlbumId
    {
        get => GetValue(AlbumIdProperty);
        set => SetValue(AlbumIdProperty, value);
    }

    public CachedImage()
    {
        PropertyChanged += OnPropertyChanged;
    }

    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != AlbumIdProperty)
        {
            return;
        }

        if (e.NewValue is AlbumId newAlbumId)
        {
            if (newAlbumId != AlbumId.Empty)
            {
                Source = AlbumArtworkCache.GetArtworkImage(newAlbumId);
            }
        }

        if (e.OldValue is AlbumId oldAlbumId)
        {
            if (oldAlbumId != AlbumId.Empty)
            {
                //AlbumArtworkCache.ReleaseImage(oldAlbumId);
            }
        }
    }
}