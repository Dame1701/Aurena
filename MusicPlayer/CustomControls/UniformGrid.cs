using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace MusicPlayer.CustomControls;

public class UniformGrid : Grid
{
    public UniformGrid()
    {
        //AttachedToVisualTree += OnAttachedToVisualTree;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
    }

    /*
    private double _storedSize;
    
    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        var scrollerViewer = this.FindAncestorOfType<ScrollViewer>();
        scrollerViewer.ScrollChanged += (o, args) =>
        {
            if (args.ExtentDelta.Length > 0)
            {
                if (Bounds.Width != 200)
                {
                    _storedSize = Bounds.Width;
                }

                Height = Bounds.Width;
                Console.WriteLine(_storedSize);
            }
            
            if (args.OffsetDelta.Length > 0)
            {
                Height = _storedSize;
                Width = _storedSize;
            }
        };
        
      
        var window = this.GetVisualRoot() as Window;
        window.Resized += (_, __) =>
        {
            _storedSize = Bounds.Width;
            Height = Bounds.Width;
        };
    }*/
}