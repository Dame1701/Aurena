// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public abstract class EditorViewModel : ReactiveObject
{
    private bool _isSelected;
    public abstract MaterialIconKind Icon { get; }

    public abstract string FriendlyName { get; }

    public abstract string EditorName { get; }

    public virtual double MinWidth => 520;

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