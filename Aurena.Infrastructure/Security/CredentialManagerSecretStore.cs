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

    private CredentialManagerSecretStore(ICredentialStore store)
    {
        _store = store;
    }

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

    /// <summary>
    ///     The secret store for this machine: GCM's, or an in-memory stand-in when GCM cannot be built.
    /// </summary>
    internal static ISecretStore Create(ILogger<CredentialManagerSecretStore> logger)
        => Create(logger, CredentialManager.Create);

    /// <summary>
    ///     The GCM factory is a seam — see <see cref="LinuxCredentialStoreSelector.Create" />.
    /// </summary>
    internal static ISecretStore Create(
        ILogger<CredentialManagerSecretStore> logger, Func<string, ICredentialStore> createStore)
    {
        // GCM cannot build at all without a git to resolve, so this comes first: on a machine with none it
        // points GCM at the git we ship, which is what keeps the OS keyring reachable there.
        GitExecutableShim.Ensure(logger);

        // Linux is the one platform where GCM has no default backing store, so the store is chosen for it
        // rather than simply constructed. See LinuxCredentialStoreSelector.
        var store = LinuxCredentialStoreSelector.Create(StoreNamespace, logger, createStore);
        if (store is not null)
        {
            return new CredentialManagerSecretStore(store);
        }

        // GCM is unusable on this machine (it needs a `git` on the path before it binds any store, and a
        // Flatpak sandbox has none). Secrets then live for this run only: the user re-enters a NAS or
        // server password, which is a working app — refusing to start is not.
        logger.LogError(
            "No credential manager is available, so secrets will be kept in memory for this run only "
            + "and must be re-entered after a restart. Install git, or set {Variable}.",
            LinuxCredentialStoreSelector.StoreVariable);
        return new InMemorySecretStore();
    }
}