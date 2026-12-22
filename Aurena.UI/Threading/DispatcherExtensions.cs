// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Extensions;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Aurena.UI.Threading;

// Avalonia's IDispatcher interface only exposes Post — InvokeAsync lives on the concrete Dispatcher
// class, not the interface. These extensions give the injected IDispatcher seam the full "run on the
// UI thread and await it" vocabulary, built over Post + a TaskCompletionSource. With the real
// dispatcher the action is queued to the UI thread and the task completes when it runs; with a test
// dispatcher that runs Post inline, the task completes synchronously — which is what makes the
// dispatcher-bound view models deterministically testable.
public static class DispatcherExtensions
{
    public static Task InvokeAsync(this IDispatcher dispatcher, Action action)
    {
        var tcs = new TaskCompletionSource();
        dispatcher.Post(() =>
        {
            try
            {
                action();
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    public static Task<T> InvokeAsync<T>(this IDispatcher dispatcher, Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>();
        dispatcher.Post(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    // Fire-and-forget UI mutation from an event handler: marshal to the UI thread, run the action, and
    // log (rather than throw) if it fails — a faulted Post would otherwise tear down the dispatcher loop.
    // Collapses the InvokeAsync(() => { try { … } catch { logger.LogUiOperationFailed(…) } }) boilerplate
    // that every event-driven view model was repeating by hand.
    public static void PostGuarded(this IDispatcher dispatcher, ILogger logger, string operation, Action action)
    {
        dispatcher.Post(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                logger.LogUiOperationFailed(operation, ex);
            }
        });
    }
}