// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Runtime.CompilerServices;
using ReactiveUI.Builder;

namespace Aurena.Tests;

internal static class ReactiveUiTestInit
{
    [ModuleInitializer]
    internal static void Init()
    {
        RxAppBuilder.CreateReactiveUIBuilder()
            .WithMainThreadScheduler(CurrentThreadScheduler.Instance)
            .WithCoreServices()
            .BuildApp();
    }
}