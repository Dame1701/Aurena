// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using Aurena.Core.MessageBus;

namespace AudioTransformation.Plugin.Design;

/// <summary>Design-time only: the previewer has no bus, so nothing is published or delivered.</summary>
internal sealed class NullMessageBus : IMemoryMessageBus
{
    public IDisposable Subscribe<T>(Action<T> handler)
        => Disposable.Empty;

    public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        => Disposable.Empty;

    public void Publish<T>(T domainEvent) where T : class
    {
    }

    public void PublishSync<T>(T domainEvent) where T : class
    {
    }
}
