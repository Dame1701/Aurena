using System.Reactive.Concurrency;
using System.Runtime.CompilerServices;
using ReactiveUI;
using ReactiveUI.Builder;

namespace Audora.Tests;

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
