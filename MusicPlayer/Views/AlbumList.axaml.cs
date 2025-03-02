using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Views;

public partial class AlbumList : UserControl
{
    private static bool _firstLoad = true;
    private static double _lastScrollPosition = 0;
    
    public AlbumList()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_firstLoad)
        {
            _firstLoad = false;
            if (DataContext is AlbumListViewModel vm)
            {
                vm.GetAlbumsFromDb();
            }
        }
        
        /*
        ScrollViewer.Offset = new Vector(ScrollViewer.Offset.X, _lastScrollPosition);
        ScrollViewer.ScrollChanged += (_, args) =>
        {
            if (args.OffsetDelta.Y != 0 && Math.Abs(args.OffsetDelta.Y - _lastScrollPosition) > 0.001)
            {
                _lastScrollPosition += args.OffsetDelta.Y;
                Debug.WriteLine(_lastScrollPosition);
            }
        };
        */
        base.OnAttachedToVisualTree(e);
    }
}