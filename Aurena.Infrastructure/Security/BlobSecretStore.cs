// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Security;

namespace Aurena.Infrastructure.Security;

// Files every secret as one JSON map in a single OS-store entry (SecretStoreNaming.VaultKey), on top of
// whichever per-key store the platform provides.
//
// macOS is the reason. The keychain grants access per *entry*, so one entry per secret asked the user
// once per secret — and again after every rebuild, because the grant is recorded against a code signature
// that an ad-hoc build changes each time. One entry is one grant. Windows Credential Manager and the
// Secret Service have no per-app ACL and so no prompt to save, but they are wrapped too: the map then
// lives in one place with one set of tests instead of being reimplemented inside three native stores.
//
// The map is read once and held for the process. That is the other half of the same problem — Subsonic
// hydrates its password twice (the snapshot singleton and IOptions), and every read was a fresh trip to
// the OS store. The app is single-instance, so a cached map cannot go stale behind another writer.
internal sealed class BlobSecretStore : ISecretStore
{
    private readonly ISecretStore _backing;
    private readonly Lock _gate = new();

    // Keys whose pre-vault entry has already been dealt with, so the per-key layout is consulted at most
    // once per key per run. Nothing enumerates an OS credential store portably, so migration is lazy:
    // a key proves itself absent by being looked for, and only the keys that are never set keep costing
    // that one (prompt-free, item-not-found) lookup per run.
    private readonly HashSet<string> _reconciled = new(StringComparer.Ordinal);

    private Dictionary<string, string>? _secrets;

    internal BlobSecretStore(ISecretStore backing)
    {
        _backing = backing;
    }

    public string? Get(string key)
    {
        RejectReservedKey(key);

        lock (_gate)
        {
            return Secrets().TryGetValue(key, out var value) ? value : Adopt(key);
        }
    }

    public void Set(string key, string? value)
    {
        RejectReservedKey(key);

        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        lock (_gate)
        {
            var secrets = Secrets();

            // An unchanged secret is not rewritten: settings save on every edit, and rewriting the entry
            // is what re-opens the access question on the platforms that ask one.
            if (!secrets.TryGetValue(key, out var stored) || !string.Equals(stored, value, StringComparison.Ordinal))
            {
                secrets[key] = value;
                Flush(secrets);
            }

            Retire(key);
        }
    }

    public void Delete(string key)
    {
        RejectReservedKey(key);

        lock (_gate)
        {
            var secrets = Secrets();
            if (secrets.Remove(key))
            {
                Flush(secrets);
            }

            Retire(key);
        }
    }

    /// <summary>
    ///     The map, read from the OS store on first use and held thereafter.
    /// </summary>
    private Dictionary<string, string> Secrets()
        => _secrets ??= Deserialise(_backing.Get(SecretStoreNaming.VaultKey));

    /// <summary>
    ///     Takes over a secret the per-key layout stored before this one existed, so an installed machine
    ///     keeps the credentials it already had rather than asking the user to type them again.
    /// </summary>
    private string? Adopt(string key)
    {
        if (!_reconciled.Add(key))
        {
            return null;
        }

        var inherited = _backing.Get(key);
        if (inherited is null)
        {
            return null;
        }

        _secrets![key] = inherited;
        Flush(_secrets);
        _backing.Delete(key);
        return inherited;
    }

    /// <summary>
    ///     Drops any pre-vault entry for a key the vault now owns. Skipping this would strand the previous
    ///     value in the OS store for good — once the vault answers for a key, nothing reads the old entry
    ///     again to notice it is there.
    /// </summary>
    private void Retire(string key)
    {
        if (_reconciled.Add(key))
        {
            _backing.Delete(key);
        }
    }

    private void Flush(Dictionary<string, string> secrets)
        => _backing.Set(
            SecretStoreNaming.VaultKey,
            secrets.Count == 0
                ? null
                : JsonSerializer.Serialize(secrets, SecretVaultJsonContext.Default.DictionaryStringString));

    private static Dictionary<string, string> Deserialise(string? json)
        => (string.IsNullOrEmpty(json)
               ? null
               : JsonSerializer.Deserialize(json, SecretVaultJsonContext.Default.DictionaryStringString))
           ?? new Dictionary<string, string>(StringComparer.Ordinal);

    private static void RejectReservedKey(string key)
    {
        if (string.Equals(key, SecretStoreNaming.VaultKey, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"'{key}' is reserved for the entry holding every secret and cannot be used as a secret key.",
                nameof(key));
        }
    }
}