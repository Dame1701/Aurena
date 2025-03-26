using Audora.Views;
using Avalonia.Controls;

namespace Audora.ViewModels.MediaPools;

public class AudioProcessingEditorViewModel : IAudioProcessingEditorViewModel
{
    public Editor EditorType => Editor.AudioProcessing;
    public UserControl View { get; }

    public AudioProcessingEditorViewModel()
    {
        View = new AudioProcessingEditorView();
        View.DataContext = this;
    }
}