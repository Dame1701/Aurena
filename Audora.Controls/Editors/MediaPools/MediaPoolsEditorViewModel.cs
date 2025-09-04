// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;

namespace Audora.Controls.Editors;

public class MediaPoolsEditorViewModel : IMediaPoolsEditorViewModel
{
    public Editor EditorType => Editor.MediaPools;
    public UserControl View { get; }

    public MediaPoolsEditorViewModel()
    {
        View = new MediaPoolsEditorView();
        View.DataContext = this;
    }
}