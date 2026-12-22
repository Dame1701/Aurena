// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
    // Gates InitialiseOnceAsync to the first activation; WhenActivated re-fires on every tab switch.
    private bool _initialised;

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
                .StartAsync(RunInitialisationAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Plugin initialisation failed"))
                .DisposeWith(disposables);
        });
    }

    public abstract IconDescriptor Icon { get; }

    public abstract string FriendlyName { get; }

    public abstract string PluginName { get; }

    public virtual IPluginDetailsViewModel? DetailsViewModel => null;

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

    /// <summary>
    ///     Runs on <b>every</b> activation — each tab switch re-attaches the view and re-fires this. Override
    ///     only for work that must genuinely re-evaluate on re-entry: adopting an operation that started while
    ///     the tab was hidden (an in-flight scan), or re-reading a cheap flag. One-time loading and
    ///     bus-subscription wiring belong in <see cref="InitialiseOnceAsync" /> — not here — or they repeat on
    ///     every switch.
    /// </summary>
    protected virtual Task InitialiseAsync()
        => Task.CompletedTask;

    /// <summary>
    ///     Runs <b>once</b>, on the first activation only; the base gates it centrally so no tab hand-rolls its
    ///     own guard flag. The place for one-time work: the initial library request/stream, a first data fetch,
    ///     and bus subscriptions not tied to the activation lifetime. Re-running these on every tab switch
    ///     re-streams data and re-wires handlers needlessly — and visibly, as a rebuilt filter/badge strip
    ///     flickers — which is the duplication this hook removes.
    /// </summary>
    protected virtual Task InitialiseOnceAsync()
        => Task.CompletedTask;

    protected abstract void ScanForMedia();

    // Orchestrates both hooks on activation. WhenActivated re-fires on every tab switch, so the per-activation
    // hook always runs and the once-only hook is gated to the first activation here — the single guard every
    // tab shares, instead of each re-implementing (and occasionally forgetting) its own.
    private async Task RunInitialisationAsync()
    {
        await InitialiseAsync();
        if (_initialised)
        {
            return;
        }

        _initialised = true;
        await InitialiseOnceAsync();
    }
}