// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.ViewModels.Editors;

public interface IAudioProcessingEditorViewModel : IEditorViewModel;

public class AudioProcessingEditorViewModel : IAudioProcessingEditorViewModel
{
    public Editor EditorType => Editor.AudioProcessing;

    public AudioProcessingEditorViewModel()
    {
    }
}