using Audora.Core.MessageBus;
using Material.Icons;

namespace Audora.ViewModels.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.Cog;
    public override string FriendlyName  => "Settings";
    public override string EditorName => "Settings";
    
    public SettingsEditorViewModel(IMemoryMessageBus messageBus)
    {
    }
}