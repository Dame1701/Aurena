// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.Cog;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";
}
