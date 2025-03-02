using System;
using Avalonia.Data.Converters;
using System.Globalization;
using Avalonia.Markup.Xaml.Templates;
using MusicPlayer.Models;

namespace MusicPlayer.ValueConverters;

public class AlbumListViewTypeTemplateConverter : IValueConverter
{
    public required DataTemplate AlbumListViewTemplate { get; set; }
    
    public required DataTemplate TrackListViewTemplate { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is AlbumTrackListView view)
        {
            switch (view)
            {
                case AlbumTrackListView.Albums:
                    return AlbumListViewTemplate.Build(parameter);
                case AlbumTrackListView.Track:
                    return TrackListViewTemplate.Build(parameter);
                default:
                    return null;
            }
        }
        return null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
