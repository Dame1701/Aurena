// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Runtime.CompilerServices;
using ReactiveUI.Builder;

namespace AudioTransformation.Plugin.Tests;

// Initializes ReactiveUI for the test assembly so ReactiveObject-based view models (the Ripper tab)
// work without an Avalonia app. A [ModuleInitializer] runs once when this test assembly
// loads, before any test touches ReactiveUI. Mirrors Aurena.Tests/ReactiveUiTestInit.cs.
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