using Avalonia.Controls;

namespace MusicPlayer.CustomControls;

public class UniformBorder : Border
{
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        Height = Bounds.Width;
        base.OnSizeChanged(e);
    }
}