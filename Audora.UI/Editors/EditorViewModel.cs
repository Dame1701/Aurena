// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Avalonia.Media;
using Material.Icons;
using ReactiveUI;
using Serilog;

namespace Audora.UI.Editors;

public abstract class EditorViewModel : ReactiveObject, IActivatableViewModel
{
    protected EditorViewModel()
    {
        this.WhenActivated(disposables =>
        {
            Observable
                .StartAsync(InitialiseAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Editor initialisation failed"))
                .DisposeWith(disposables);
        });
    }

    public abstract MaterialIconKind Icon { get; }

    public virtual Geometry? CustomIconGeometry => null;

    public abstract string FriendlyName { get; }

    public abstract string EditorName { get; }

    public virtual double MinWidth => 520;

    public virtual bool Resizable => false;

    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    }

    public ICommand? SelectCommand { get; set; }

    public ViewModelActivator Activator { get; } = new();

    /// <summary>
    ///     Override to perform async initialisation when the editor is first activated.
    ///     Called automatically by the ReactiveUI activation pipeline — do not call manually.
    /// </summary>
    public virtual Task InitialiseAsync()
    {
        return Task.CompletedTask;
    }
}