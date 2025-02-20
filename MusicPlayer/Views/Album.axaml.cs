using Avalonia;
using Avalonia.Controls;

namespace MusicPlayer.Views;

public partial class Album : UserControl
{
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
                    // Need to change the 6, 5, 4 columns based on size somehow
                    CalculatedWidth = args.NewSize.Width / 2;
                    CalculatedHeight = CalculatedWidth + 30;
                    // TODO calculate the actual height to make the artwork square
                };
            }
        };
    }
}