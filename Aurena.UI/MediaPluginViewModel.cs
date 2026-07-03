// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Shell;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;

namespace Aurena.UI;

public abstract class MediaPluginViewModel : ViewModelBase
{
    protected MediaPluginViewModel(IDispatcher? dispatcher = null, IMemoryMessageBus? messageBus = null)
        : base(dispatcher, messageBus)
    {
        ScanForMediaCommand = ReactiveCommand.Create(ScanForMedia);
        ToggleSortDirectionCommand = ReactiveCommand.Create(() =>
        {
            SortDescending = !SortDescending;
            OnSortDirectionChanged();
        });

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.OperationInfo)
                .Where(msg => !string.IsNullOrEmpty(msg))
                .Throttle(TimeSpan.FromSeconds(0.1))
                .Subscribe(_ => ShowOperationInfoMessage = false)
                .DisposeWith(disposables);

            Observable
                .StartAsync(InitialiseAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Plugin initialisation failed"))
                .DisposeWith(disposables);
        });
    }

    public abstract IconDescriptor Icon { get; }

    public abstract string FriendlyName { get; }

    public abstract string PluginName { get; }

    public virtual IPluginDetailsViewModel? DetailsViewModel => null;

    /// <summary>
    ///     The view model rendered in the host's search-results area while this plugin is active.
    ///     Each search-capable plugin owns its own results view; the host is agnostic to the type.
    ///     Null when the plugin does not support search.
    /// </summary>
    public virtual ISearchResultsViewModel? SearchResultsViewModel => null;

    public virtual bool SupportsSearch => false;

    /// <summary>
    ///     The shell mode this plugin imposes while it is the active tab, or null for the standard player
    ///     shell. Lets a plugin reshape the transport/navigation without the host knowing the plugin.
    /// </summary>
    public virtual ShellMode? ShellMode => null;

    public virtual IReadOnlyList<SortOption> SortOptions => [];

    public bool SortDescending
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ToggleSortDirectionCommand { get; }

    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    }

    public bool IsVisible
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = true;

    public string OperationInfo
    {
        get;
        protected set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            ShowOperationInfoMessage = !string.IsNullOrEmpty(value);
        }
    } = string.Empty;

    public bool ShowOperationInfoMessage
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand? SelectCommand { get; set; }

    public ICommand ScanForMediaCommand { get; }

    /// <summary>
    ///     Whether this plugin owns the given collection (its tracks belong to this plugin's library).
    ///     Used by the host to decide if a remote-control browse should navigate into this tab.
    /// </summary>
    public virtual bool OwnsCollection(TrackCollection collection)
        => false;

    protected virtual void OnSortDirectionChanged()
    {
    }

    protected virtual Task InitialiseAsync()
        => Task.CompletedTask;

    public abstract void PerformSearch(string searchTerms);
    protected abstract void ScanForMedia();
}