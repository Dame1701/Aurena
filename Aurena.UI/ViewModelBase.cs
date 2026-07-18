// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Disposables;
using System.Runtime.CompilerServices;
using Aurena.Core.MessageBus;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;

namespace Aurena.UI;

/// <summary>
///     The base class every ViewModel derives from. It exists to make one rule impossible to get wrong:
///     a ViewModel receives bus events on a <b>thread-pool</b> thread (the message bus has no UI-thread
///     affinity), so every mutation of UI-bound state must be marshalled onto the UI thread. The UI
///     thread is a ViewModel's serialization domain, exactly as the serial lane is a service's.
///     <para>
///         Use <see cref="OnUi" /> / <see cref="RunOnUi(System.Action)" /> to marshal a write, and
///         <see cref="SubscribeOnUi{T}" /> to register a bus handler whose delivery is marshalled for
///         you — a handler wired that way <i>cannot</i> forget to marshal. For a handler that must do
///         off-thread work first (DB/IO) and marshal only the write, use <see cref="Subscribe{T}" /> and
///         call <see cref="OnUi" /> on the write. See <c>docs/ui-threading.md</c>.
///     </para>
///     <para>
///         The dispatcher defaults to the ambient <see cref="Dispatcher.UIThread" />, so a data/item
///         ViewModel that never marshals reparents with a one-token base change and supplies nothing. A
///         ViewModel that marshals passes its injected <see cref="IDispatcher" /> to <c>base(...)</c> so
///         tests can substitute <c>ImmediateDispatcher</c>.
///     </para>
/// </summary>
public abstract class ViewModelBase : ReactiveObject, IActivatableViewModel, IDisposable
{
    private readonly IDispatcher _dispatcher;
    private readonly IMemoryMessageBus? _messageBus;

    protected ViewModelBase(IDispatcher? dispatcher = null, IMemoryMessageBus? messageBus = null)
    {
        _dispatcher = dispatcher ?? Dispatcher.UIThread;
        _messageBus = messageBus;
    }

    /// <summary>
    ///     Disposables torn down on <see cref="Dispose" />. Singletons (container-rooted) never dispose,
    ///     so these live for the session; owner-scoped ViewModels are disposed by their owner.
    /// </summary>
    protected CompositeDisposable Disposables { get; } = new();

    public ViewModelActivator Activator { get; } = new();

    public virtual void Dispose()
    {
        Disposables.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Marshal a UI-state mutation onto the UI thread, logging (not throwing) on failure — a faulted
    ///     <c>Post</c> would otherwise tear down the dispatcher loop. The fire-and-forget UI-write path.
    /// </summary>
    protected void OnUi(Action action, [CallerMemberName] string operation = "")
        => _dispatcher.Post(Guarded(action, operation));

    /// <summary>As <see cref="OnUi(System.Action,string)" />, at an explicit dispatcher priority.</summary>
    protected void OnUi(Action action, DispatcherPriority priority, [CallerMemberName] string operation = "")
        => _dispatcher.Post(Guarded(action, operation), priority);

    private Action Guarded(Action action, string operation)
        => () =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "UI operation '{Operation}' failed in {ViewModel}", operation, GetType().Name);
            }
        };

    /// <summary>Marshal onto the UI thread and await completion; exceptions propagate to the caller.</summary>
    protected Task RunOnUi(Action action)
        => _dispatcher.InvokeAsync(action);

    protected Task<T> RunOnUi<T>(Func<T> func)
        => _dispatcher.InvokeAsync(func);

    /// <summary>
    ///     Subscribe to a bus event with delivery automatically marshalled onto the UI thread — the
    ///     correct-by-construction path for a handler that mutates UI-bound state. The subscription's
    ///     lifetime is tracked in <see cref="Disposables" />.
    /// </summary>
    protected void SubscribeOnUi<T>(Action<T> handler)
    {
        RequireBus();
        Disposables.Add(_messageBus!.Subscribe<T>(e => OnUi(() => handler(e), typeof(T).Name), GetType().Name));
    }

    /// <summary>
    ///     Subscribe on the bus lane <i>without</i> auto-marshalling — for a handler that does off-thread
    ///     work first and marshals only its UI write via <see cref="OnUi" />. Lifetime-tracked.
    /// </summary>
    protected void Subscribe<T>(Action<T> handler)
    {
        RequireBus();
        Disposables.Add(_messageBus!.Subscribe(handler, GetType().Name));
    }

    /// <summary>Async counterpart of <see cref="Subscribe{T}" />; the handler's <c>Task</c> is awaited by the bus.</summary>
    protected void SubscribeAsync<T>(Func<T, Task> handler)
    {
        RequireBus();
        Disposables.Add(_messageBus!.SubscribeAsync(handler, GetType().Name));
    }

    private void RequireBus()
    {
        if (_messageBus is null)
        {
            throw new InvalidOperationException(
                $"{GetType().Name} used a bus subscription helper but did not pass an IMemoryMessageBus to base(...).");
        }
    }

    /// <summary>
    ///     Shared behaviour for a settings section fronted by an enable switch (see the
    ///     <c>ToggleableSection</c> control): call this from the enable-flag setter, right after
    ///     <c>RaiseAndSetIfChanged</c>. Turning the feature <b>off</b> persists immediately via
    ///     <paramref name="save" /> — the section's own Save/Apply button greys out with the rest of the
    ///     controls, so this is the only way the disabled state gets written. <paramref name="onEnabled" />
    ///     / <paramref name="onDisabled" /> carry any section-specific side effects for each transition.
    /// </summary>
    protected static void OnFeatureToggled(bool enabled, ReactiveCommand<Unit, Unit> save,
        Action? onEnabled = null, Action? onDisabled = null)
    {
        if (enabled)
        {
            onEnabled?.Invoke();
        }
        else
        {
            onDisabled?.Invoke();
            save.Execute().Subscribe();
        }
    }
}