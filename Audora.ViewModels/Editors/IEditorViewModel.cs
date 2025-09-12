// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;

namespace Audora.ViewModels.Editors;

public interface IEditorViewModel
{
    MaterialIconKind Icon { get; }
    
    string FriendlyName { get; }

    string EditorName { get; }

    bool IsSelected { get; set; }
}