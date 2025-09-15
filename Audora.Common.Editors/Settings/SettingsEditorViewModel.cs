using Audora.Core.MessageBus;
using Audora.ViewModels.Editors;
using Material.Icons;

namespace Audora.Common.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.Cog;
    public override string FriendlyName  => "Settings";
    public override string EditorName => "Settings";
    
    public SettingsEditorViewModel(IMemoryMessageBus messageBus)
    {
    }
}