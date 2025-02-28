using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MusicPlayer.Views;

public partial class Album : Button
{
    public double MinimumItemWidth { get; set; } = 200;

    // TODO find a way to get the scrollbar width programatically
    private const double ScrollBarWidth = 18;

    public static readonly StyledProperty<double> CalculatedWidthProperty =
        AvaloniaProperty.Register<Album, double>(nameof(CalculatedWidth), 100);

    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<Album, double>(nameof(CalculatedHeight), 100);

    public double CalculatedWidth
    {
        get => GetValue(CalculatedWidthProperty);
        set => SetValue(CalculatedWidthProperty, value);
    }

    public double CalculatedHeight
    {
        get => GetValue(CalculatedHeightProperty);
        set => SetValue(CalculatedHeightProperty, value);
    }

    public Album()
    {
        InitializeComponent();

        AttachedToVisualTree += (_, _) =>
        {
            if (Parent is ItemsRepeater itemsRepeater)
            {
                itemsRepeater.SizeChanged += (_, _) =>
                {
                    var actualRepeaterWidth = 
                        itemsRepeater.Bounds.Width - (itemsRepeater.Margin.Left + itemsRepeater.Margin.Right);

                    // Margin per item
                    var actualMinimumItemWidth = MinimumItemWidth + Margin.Left + Margin.Right;

                    // Calculate how many items at the MinimumSize we can get on one row and round down to nearest int
                    var numberOnEachRow = (int)(actualRepeaterWidth / actualMinimumItemWidth); // > 0 
                    if (numberOnEachRow == 0)
                    {
                        numberOnEachRow = 1;
                    }

                    // Calculate the remainder per item to fill the space
                    var remainderPerItemToFillSpace =
                        (actualRepeaterWidth - numberOnEachRow * actualMinimumItemWidth) / numberOnEachRow;

                    // New size is remainder plus the minimum size
                    CalculatedWidth = actualMinimumItemWidth + remainderPerItemToFillSpace - ScrollBarWidth;

                    var albumInfoHeight =
                        AlbumInfoGrid.Bounds.Height +
                        AlbumInfoGrid.Margin.Top +
                        AlbumInfoGrid.Margin.Bottom;

                    CalculatedHeight = CalculatedWidth + albumInfoHeight;
                };
            }
        };
    }

    private void Button_OnClick(object? sender, RoutedEventArgs e)
    {
        AlbumContextMenu?.Open(sender as Control);
    }
    
    private void MenuItem_GetAlbumArtworkClick(object? sender, RoutedEventArgs e)
    {
        
    }
}