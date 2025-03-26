using Audora.Views;
using Avalonia.Controls;

namespace Audora.ViewModels.MediaPools;

public class SettingsEditorViewModel : ISettingdEditorViewModel
{
    public Editor EditorType => Editor.Settings;
    public UserControl View { get; }

    public SettingsEditorViewModel()
    {
        View = new AudioProcessingEditorView();
        View.DataContext = this;
    }
}