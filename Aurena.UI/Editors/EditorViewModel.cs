// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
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

    /// <summary>
    ///     True when this editor is the settings face of a content tab (Playlists, Podcasts, CD Ripper, …), so
    ///     its icon sits with the tab editors at the top of the editor strip. False (the default) is a
    ///     standalone settings / config editor, grouped and pinned to the bottom of the strip. The host groups
    ///     generically by this flag — it never names an individual editor or plugin.
    /// </summary>
    public virtual bool IsTabEditor => false;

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
    ///     Override to (re)load this editor's state. Runs on <b>every</b> open, not just the first: editors are
    ///     reused singletons swapped through the host's content control, so re-selecting one re-activates its
    ///     view and re-fires this — by design, an editor refreshes its live state each time it opens (current
    ///     drives, current pools, a reset password-reveal). Keep it idempotent; do not treat it as a one-time
    ///     hook. Called automatically by the ReactiveUI activation pipeline — do not call manually.
    /// </summary>
    public virtual Task InitialiseAsync() => Task.CompletedTask;
}