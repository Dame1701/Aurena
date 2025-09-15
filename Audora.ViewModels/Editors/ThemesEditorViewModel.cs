// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Material.Icons;

namespace Audora.ViewModels.Editors;

public class ThemesEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.ThemeLightDark;
    public override string FriendlyName  => "Themes";
    public override string EditorName => "Themes";
    
    public ThemesEditorViewModel(IMemoryMessageBus messageBus)
    {
    }
}