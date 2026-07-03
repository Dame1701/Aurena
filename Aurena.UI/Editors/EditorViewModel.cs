// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.MessageBus;
using Aurena.UI.Icons;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

public abstract class EditorViewModel : ViewModelBase
{
    protected EditorViewModel(IDispatcher? dispatcher = null, IMemoryMessageBus? messageBus = null)
        : base(dispatcher, messageBus)
    {
        this.WhenActivated(disposables =>
        {
            Observable
                .StartAsync(InitialiseAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Editor initialisation failed"))
                .DisposeWith(disposables);
        });
    }

    public abstract IconDescriptor Icon { get; }

    public abstract string FriendlyName { get; }

    public abstract string EditorName { get; }

    public virtual double MinWidth => 660;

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

    /// <summary>
    ///     Override to perform async initialisation when the editor is first activated.
    ///     Called automatically by the ReactiveUI activation pipeline — do not call manually.
    /// </summary>
    public virtual Task InitialiseAsync()
        => Task.CompletedTask;
}