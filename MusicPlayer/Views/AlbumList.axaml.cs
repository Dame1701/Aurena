using Avalonia;
using Avalonia.Controls;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Views;

public partial class AlbumList : UserControl
{
    public AlbumList()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is AlbumListViewModel vm)
        {
            vm.GetAlbumsFromDb();
        }
        
        base.OnAttachedToVisualTree(e);
    }
}