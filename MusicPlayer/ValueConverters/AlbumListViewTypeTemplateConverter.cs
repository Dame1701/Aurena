using System;
using Avalonia.Data.Converters;
using System.Globalization;
using Avalonia.Markup.Xaml.Templates;
using MusicPlayer.Views;

namespace MusicPlayer.ValueConverters;

public class AlbumListViewTypeTemplateConverter : IValueConverter
{
    public required DataTemplate AlbumListViewTemplate { get; set; }
    
    public required DataTemplate TrackListViewTemplate { get; set; }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is AlbumListViewType viewType)
        {
            switch (viewType)
            {
                case AlbumListViewType.AlbumListView:
                    return AlbumListViewTemplate.Build(parameter);
                case AlbumListViewType.TrackListView:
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
