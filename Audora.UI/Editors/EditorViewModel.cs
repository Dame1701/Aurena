// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public abstract class EditorViewModel : ReactiveObject
{
    public abstract MaterialIconKind Icon { get; }

    public abstract string FriendlyName { get; }

    public abstract string EditorName { get; }

    public virtual double MinWidth => 520;
    
    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    }

    public virtual Task InitialiseAsync()
    {
        return Task.CompletedTask;
    }
}