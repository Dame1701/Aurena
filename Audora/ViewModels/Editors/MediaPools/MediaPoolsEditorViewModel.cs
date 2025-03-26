using Audora.Views;
using Avalonia.Controls;

namespace Audora.ViewModels.MediaPools;

public class MediaPoolsEditorViewModel : IMediaPoolsEditorViewModel
{
    public Editor EditorType => Editor.MediaPools;
    public UserControl View { get; }

    public MediaPoolsEditorViewModel()
    {
        View = new MediaPoolsEditorView();
        View.DataContext = this;
    }
}