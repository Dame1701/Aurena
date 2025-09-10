using Audora.ViewModels.Editors;
using Avalonia.Controls;

namespace Audora.Controls.Editors;

public class SettingsEditorViewModel : ISettingdEditorViewModel
{
    public Editor EditorType => Editor.Settings;
    public UserControl View { get; }

    public SettingsEditorViewModel()
    {
        View = new SettingsEditorView();
        View.DataContext = this;
    }
}