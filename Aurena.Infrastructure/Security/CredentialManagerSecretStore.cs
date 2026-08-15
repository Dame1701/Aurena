// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
using GitCredentialManager;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Security;

// ISecretStore backed by Git Credential Manager's cross-platform store: the macOS Keychain, Windows
// Credential Manager, or Linux Secret Service (libsecret) as appropriate for the host OS. Our single
// stable key maps onto the store's (service, account) pair — the key is the service and the account
// is a fixed constant, so one key addresses exactly one secret.
internal sealed class CredentialManagerSecretStore : ISecretStore
{
    // Namespaces every entry so Aurena's secrets stay distinct from anything else on the machine
    // (e.g. git's own credentials in the same OS store).
    private const string StoreNamespace = "aurena";

    // A key already identifies the secret uniquely, so the account slot is a fixed marker rather than
    // a second axis.
    private const string Account = "aurena";

    private readonly ICredentialStore _store;

    // Linux is the one platform where GCM has no default backing store, so the store is chosen for it
    // rather than simply constructed. See LinuxCredentialStoreSelector.
    public CredentialManagerSecretStore(ILogger<CredentialManagerSecretStore> logger)
        => _store = LinuxCredentialStoreSelector.Create(StoreNamespace, logger);

    public string? Get(string key)
        => _store.Get(key, Account)?.Password;

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        _store.AddOrUpdate(key, Account, value);
    }

    public void Delete(string key)
        => _store.Remove(key, Account);
}
