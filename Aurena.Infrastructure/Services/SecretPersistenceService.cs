// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Security;

namespace Aurena.Infrastructure.Services;

// Subscribes to settings-changed events and routes their secret field(s) into the OS credential store,
// keeping secrets out of the JSON that SettingsPersistenceService writes. Symmetric to that service:
// same bus, same contributor pattern, different sink.
public sealed class SecretPersistenceService : ISecretPersistenceService
{
    private readonly List<object> _handlerRoots = [];
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISecretStore _secretStore;

    public SecretPersistenceService(
        IMemoryMessageBus messageBus,
        ISecretStore secretStore,
        IEnumerable<ISecretPersistenceContributor> contributors)
    {
        _messageBus = messageBus;
        _secretStore = secretStore;

        foreach (var contributor in contributors)
        {
            contributor.Configure(this);
        }
    }

    public void Register<TEvent>(Func<TEvent, IEnumerable<(string Key, string? Value)>> extract)
        where TEvent : AppEvent
    {
        Func<TEvent, Task> handler = e =>
        {
            foreach (var (key, value) in extract(e))
            {
                _secretStore.Set(key, value);
            }

            return Task.CompletedTask;
        };

        _handlerRoots.Add(handler);
        _messageBus.SubscribeAsync(handler);
    }
}