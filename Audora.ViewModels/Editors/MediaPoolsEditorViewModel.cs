// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;

namespace Audora.ViewModels.Editors;

public class MediaPoolsEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.Harddisk;
    
    public override string FriendlyName => "Media Pools";
    
    public override string EditorName => "MediaPools";
    
    public MediaPoolsEditorViewModel()
    {
    }
}