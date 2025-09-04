// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;

namespace Audora.Controls.Editors;

public interface IEditorViewModel
{
    Editor EditorType { get; }
    UserControl View { get; }
}