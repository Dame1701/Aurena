// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Reactive;

/// <summary>
///     AOT-safe replacement for ReactiveUI's view-side <c>WhenActivated</c>. ReactiveUI's overload is
///     annotated <c>[RequiresUnreferencedCode]</c> because it resolves the activation signal through a
///     reflection-based <c>IActivationForViewFetcher</c> and observes the view model via a string-keyed
///     <c>WhenAnyValue("ViewModel")</c>. This drives activation directly from Avalonia's strongly-typed
///     <see cref="Avalonia.Controls.Control.Loaded" />/<see cref="Avalonia.Controls.Control.Unloaded" />
///     events and the typed <c>ViewModelProperty</c> observable, so it carries no trim/AOT warnings while
///     preserving identical behaviour (including pumping an <see cref="IActivatableViewModel" />'s activator).
///     Defined on <see cref="ReactiveUserControl{TViewModel}" /> so it wins overload resolution over
///     ReactiveUI's <c>IActivatableView</c> extension when both namespaces are imported.
/// </summary>
public static class ViewActivation
{
    /// <summary>
    ///     Whether the view under this control is the one in front, and so should be <em>activated</em>.
    ///     Inherited, so a host sets it once on the wrapper it owns and every view beneath picks it up.
    ///     Defaults to <c>true</c>: a view whose host never sets it activates on load exactly as before, so
    ///     only a host that deliberately keeps rival views mounted pays this any attention.
    /// </summary>
    public static readonly AttachedProperty<bool> IsActiveProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>(
            "IsActive", typeof(ViewActivation), true, true);

    public static void SetIsActive(Control control, bool value) => control.SetValue(IsActiveProperty, value);

    public static bool GetIsActive(Control control) => control.GetValue(IsActiveProperty);

    public static IDisposable WhenActivated<TViewModel>(
        this ReactiveUserControl<TViewModel> control,
        Action<CompositeDisposable> block)
        where TViewModel : class
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(block);

        var activation = GetActivationForControl(control);

        return new CompositeDisposable(
            HandleViewModelActivation(control, activation),
            HandleViewActivation(block, activation));
    }

    // Activation is "loaded *and* in front", not merely loaded. A host that keeps several views mounted at
    // once (the plugin-tab strip does — detaching a tab reset its ItemsRepeater and re-realised every visible
    // row on the way back, the allocation storm whose GC pauses froze the UI) marks the one on top with
    // IsActive. Without that term nothing would ever deactivate: every tab's WhenActivated block would stay
    // subscribed for the session, and teardown written to run on tab-change (JukeboxNowPlayingView cancels
    // its artwork fade there) would never run.
    private static IObservable<bool> GetActivationForControl(Control control)
    {
        var loaded = Observable
            .FromEventPattern<RoutedEventArgs>(h => control.Loaded += h, h => control.Loaded -= h)
            .Select(_ => true);

        var unloaded = Observable
            .FromEventPattern<RoutedEventArgs>(h => control.Unloaded += h, h => control.Unloaded -= h)
            .Select(_ => false);

        return loaded.Merge(unloaded)
            .StartWith(control.IsLoaded)
            .CombineLatest(control.GetObservable(IsActiveProperty), (isLoaded, isActive) => isLoaded && isActive)
            .DistinctUntilChanged();
    }

    private static IDisposable HandleViewActivation(Action<CompositeDisposable> block, IObservable<bool> activation)
    {
        var blockDisposable = new SerialDisposable();

        return new CompositeDisposable(
            activation.Subscribe(activated =>
            {
                blockDisposable.Disposable = Disposable.Empty;

                if (activated)
                {
                    var disposables = new CompositeDisposable();
                    block(disposables);
                    blockDisposable.Disposable = disposables;
                }
            }),
            blockDisposable);
    }

    private static IDisposable HandleViewModelActivation<TViewModel>(
        ReactiveUserControl<TViewModel> control,
        IObservable<bool> activation)
        where TViewModel : class
    {
        var vmDisposable = new SerialDisposable();
        var viewModelChangedDisposable = new SerialDisposable();

        return new CompositeDisposable(
            activation.Subscribe(activated =>
            {
                if (activated)
                {
                    viewModelChangedDisposable.Disposable = control
                        .GetObservable(ReactiveUserControl<TViewModel>.ViewModelProperty)
                        .Subscribe(viewModel =>
                            vmDisposable.Disposable = viewModel is IActivatableViewModel activatable
                                ? activatable.Activator.Activate()
                                : Disposable.Empty);
                }
                else
                {
                    viewModelChangedDisposable.Disposable = Disposable.Empty;
                    vmDisposable.Disposable = Disposable.Empty;
                }
            }),
            vmDisposable,
            viewModelChangedDisposable);
    }
}