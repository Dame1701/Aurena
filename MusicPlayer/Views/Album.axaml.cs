using Avalonia;
using Avalonia.Controls;

namespace MusicPlayer.Views;

public partial class Album : UserControl
{
    private const double MinimumItemWidth = 200;
    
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

        AttachedToVisualTree += (_, __) =>
        {
            if (Parent is ItemsRepeater itemsRepeater)
            {
                itemsRepeater.SizeChanged += (_, __) =>
                {
                    // TODO find a way to get the scrollbar width programatically
                    double scrollBarWidth = 18;

                    var actualRepeaterWidth = itemsRepeater.Bounds.Width - (itemsRepeater.Margin.Left + itemsRepeater.Margin.Right);
                    
                    // Margin per item
                    var actualMinimumItemWidth = MinimumItemWidth + Margin.Left + Margin.Right;
                    
                    // Calculate how many items at the MinimumSize we can get on one row and round down to nearest int
                    var numberOnEachRow = (int)(actualRepeaterWidth / actualMinimumItemWidth);
                    
                    // Calculate the remainder per item to fill the space
                    var remainderPerItemToFillSpace = (actualRepeaterWidth - numberOnEachRow * actualMinimumItemWidth) / numberOnEachRow;
                    
                    // New size it remainder plus the minimum size
                    CalculatedWidth = actualMinimumItemWidth + remainderPerItemToFillSpace - scrollBarWidth;
                    
                    CalculatedHeight = CalculatedWidth + 30;
                    // TODO calculate the actual height to make the artwork square
                };
            }
        };
    }
}