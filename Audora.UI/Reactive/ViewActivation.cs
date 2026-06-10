// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora.UI.Reactive;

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

    private static IObservable<bool> GetActivationForControl(Control control)
    {
        var loaded = Observable
            .FromEventPattern<RoutedEventArgs>(h => control.Loaded += h, h => control.Loaded -= h)
            .Select(_ => true);

        var unloaded = Observable
            .FromEventPattern<RoutedEventArgs>(h => control.Unloaded += h, h => control.Unloaded -= h)
            .Select(_ => false);

        return loaded.Merge(unloaded).DistinctUntilChanged();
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