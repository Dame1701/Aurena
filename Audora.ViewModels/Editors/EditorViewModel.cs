// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;
using ReactiveUI;

namespace Audora.ViewModels.Editors;

public abstract class EditorViewModel : ReactiveObject, IEditorViewModel
{
    public abstract MaterialIconKind Icon { get; }
    
    public abstract string FriendlyName { get; }
    
    public abstract string EditorName { get; }

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            this.RaisePropertyChanged();
        }
    }
}