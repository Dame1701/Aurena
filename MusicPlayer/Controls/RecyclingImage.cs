// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia;

namespace MusicPlayer.Controls;

public class RecyclingImage : Image
{
    private Bitmap? _currentBitmap;

    public RecyclingImage()
    {
        DataContextChanged += OnDataContextChanged;
        PropertyChanged += OnSourceChanged;
    }

    private void OnSourceChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != SourceProperty)
        {
            return;
        }

        if (_currentBitmap is not null)
        {
            _currentBitmap.Dispose();
            _currentBitmap = null;
        }

        _currentBitmap = e.NewValue as Bitmap;
    }

    private void OnDataContextChanged(object? sender, System.EventArgs e)
    {
        if (_currentBitmap is null)
        {
            return;
        }

        _currentBitmap.Dispose();
        _currentBitmap = null;
    }
}