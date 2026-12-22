// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core.Security;

namespace Aurena.Infrastructure.Security;

// A process-lifetime, in-memory ISecretStore. Used under --testmode so exercising the app on a dev
// box never touches the real OS credential store, and as the unit-test double.
internal sealed class InMemorySecretStore : ISecretStore
{
    private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);

    public string? Get(string key)
        => _secrets.TryGetValue(key, out var value) ? value : null;

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        _secrets[key] = value;
    }

    public void Delete(string key)
        => _secrets.TryRemove(key, out _);
}