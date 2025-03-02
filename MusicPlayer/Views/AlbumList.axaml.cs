using Avalonia;
using Avalonia.Controls;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Views;

public partial class AlbumList : UserControl
{
    private static bool _firstLoad = true;
    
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

        base.OnAttachedToVisualTree(e);
    }
}