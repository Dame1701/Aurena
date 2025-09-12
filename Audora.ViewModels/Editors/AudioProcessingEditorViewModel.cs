// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;

namespace Audora.ViewModels.Editors;

public class AudioProcessingEditorViewModel : EditorViewModel
{
    public override MaterialIconKind Icon => MaterialIconKind.EqualiserVertical;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName =>  "AudioProcessing";
    
    public AudioProcessingEditorViewModel()
    {
    }
    
}