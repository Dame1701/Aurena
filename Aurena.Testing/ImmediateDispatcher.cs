// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Threading;

namespace Aurena.Testing;

// A deterministic IDispatcher for tests: runs everything inline on the calling thread instead of
// queueing to a UI message loop. Pairs with Aurena.UI's DispatcherExtensions.InvokeAsync — because
// Post runs the action immediately, an awaited InvokeAsync completes synchronously, so a view model's
// dispatcher-marshalled ObservableCollection updates are visible the moment its async method returns.
public sealed class ImmediateDispatcher : IDispatcher
{
    public bool CheckAccess()
        => true;

    public void VerifyAccess()
    {
    }

    public void Post(Action action, DispatcherPriority priority = default)
    {
        action();
    }
}