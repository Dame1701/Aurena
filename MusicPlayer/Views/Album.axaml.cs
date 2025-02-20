using Avalonia.Controls;

namespace MusicPlayer.Views;

public partial class Album : UserControl
{
    public Album()
    {
        InitializeComponent();
    }

    public double CalculatedWidth { get; } = 200;
    
    public double CalculatedHeight { get; } = 400;
}