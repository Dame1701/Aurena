// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Runtime.CompilerServices;
using ReactiveUI.Builder;

namespace RetroFormats.Plugin.Tests;

// Initializes ReactiveUI for the test assembly so ReactiveObject view models (RaiseAndSetIfChanged)
// work without an Avalonia app. Runs once when the assembly loads. Mirrors Aurena.Tests.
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