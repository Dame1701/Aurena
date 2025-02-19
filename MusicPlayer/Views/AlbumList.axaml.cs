using System.Threading.Tasks;
using Avalonia.Controls;

namespace MusicPlayer.Views;

public partial class AlbumList : UserControl
{
    public AlbumList()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }
    
    public bool IsResizing { get; private set; }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        IsResizing = true;

        // Reset after a small delay (e.g., 100ms) to stop resizing
        Task.Delay(100).ContinueWith(_ => IsResizing = false);
    }
}