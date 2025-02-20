using Avalonia;
using Avalonia.Controls;

namespace MusicPlayer.Views;

public partial class Album : UserControl
{
    private const double MinimumSize = 200;
    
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

        AttachedToVisualTree += (sender, args) =>
        {
            if (Parent is ItemsRepeater itemsRepeater)
            {
                itemsRepeater.SizeChanged += (_, args) =>
                {
                    // Calculate how many items at the MinimumSize we can get on one row and round down to nearest int
                    var numberOnEachRow = (int)(args.NewSize.Width / MinimumSize);
                    
                    // Calculate the remainder per item to fill the space
                    var remainder = (args.NewSize.Width - numberOnEachRow * MinimumSize) / numberOnEachRow;
                    
                    // New size it remainder plus the minimum size
                    CalculatedWidth = MinimumSize + remainder;
                    
                    CalculatedHeight = CalculatedWidth + 30;
                    // TODO calculate the actual height to make the artwork square
                };
            }
        };
    }
}