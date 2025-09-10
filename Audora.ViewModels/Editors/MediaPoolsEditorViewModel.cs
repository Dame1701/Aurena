// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.ViewModels.Editors;

public interface IMediaPoolsEditorViewModel : IEditorViewModel;

public class MediaPoolsEditorViewModel : IMediaPoolsEditorViewModel
{
    public Editor EditorType => Editor.MediaPools;

    public MediaPoolsEditorViewModel()
    {
    }
}