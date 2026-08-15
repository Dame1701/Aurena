// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using GitCredentialManager;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Security;

// Git Credential Manager defaults its backing store on Windows (Credential Manager) and macOS
// (Keychain), but on Linux it deliberately refuses to choose one and throws "No credential store has
// been selected." on the first read. Settings hydrate their secrets while options are being
// constructed, so that first read happens during DI construction and takes the whole app down at
// startup. This supplies the default GCM won't, once, before the store is built.
internal static class LinuxCredentialStoreSelector
{
    // GCM reads this itself; setting it is how we hand it our choice. GCM also honours git's
    // `credential.credentialStore`, which we deliberately ignore: that setting is about the user's *git*
    // credentials, and Aurena's secrets are a separate namespace with different availability needs.
    internal const string StoreVariable = "GCM_CREDENTIAL_STORE";

    internal const string SecretService = "secretservice";
    internal const string Plaintext = "plaintext";

    // Read-only, and namespaced away from every real key, so probing can never disturb a stored secret.
    private const string ProbeKey = "aurena.store-probe";

    /// <summary>
    ///     Builds GCM's credential store, choosing a Linux backing store first.
    /// </summary>
    public static ICredentialStore Create(string storeNamespace, ILogger logger)
    {
        var choice = Choose(
            OperatingSystem.IsLinux(),
            Environment.GetEnvironmentVariable(StoreVariable),
            // GCM gates 'secretservice' on DISPLAY specifically, so match that rather than a broader
            // notion of "graphical" it would reject anyway.
            graphicalSession: !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")),
            libsecretPresent: NativeLibrary.TryLoad("libsecret-1.so.0", out _));

        if (choice is null)
        {
            return CredentialManager.Create(storeNamespace);
        }

        Environment.SetEnvironmentVariable(StoreVariable, choice);

        if (choice == SecretService)
        {
            // GCM binds its backing store lazily on first use, so only a real read proves the Secret
            // Service is answering — a desktop can ship libsecret with no keyring daemon behind it.
            try
            {
                var store = CredentialManager.Create(storeNamespace);
                store.Get(ProbeKey, ProbeKey);
                logger.LogInformation("Secrets are stored in the freedesktop Secret Service (desktop keyring).");
                return store;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "The freedesktop Secret Service is present but unusable.");
                Environment.SetEnvironmentVariable(StoreVariable, Plaintext);
            }
        }

        logger.LogWarning(
            "No usable desktop keyring, so secrets will be stored UNENCRYPTED under ~/.gcm/store. Set {Variable} to override.",
            StoreVariable);
        return CredentialManager.Create(storeNamespace);
    }

    /// <summary>
    ///     The store to select, or <c>null</c> to leave GCM's own choice alone. Split from the environment
    ///     it reads so the policy can be tested without one.
    /// </summary>
    internal static string? Choose(bool isLinux, string? configured, bool graphicalSession, bool libsecretPresent)
    {
        // Off Linux GCM already defaults well; and an explicit choice — including 'none' or 'gpg', which
        // we would never pick — is the user's to keep.
        if (!isLinux || !string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        // Plaintext is the deliberate fallback over 'cache'/'none': a headless appliance that silently
        // forgets its NAS password on every restart is the worse failure.
        return graphicalSession && libsecretPresent ? SecretService : Plaintext;
    }
}
