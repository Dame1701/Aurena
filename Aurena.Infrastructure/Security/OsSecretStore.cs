// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Security;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Security;

// Picks the ISecretStore for this machine: Windows Credential Manager, the macOS keychain, or the
// freedesktop Secret Service, each talked to directly through its own OS API.
//
// This used to go through Git Credential Manager, which cost a `git` on the path that it resolved and
// never ran — a Flatpak sandbox has none, so the app hung at startup — and whose Windows store could not
// address an Aurena key at all, because it parses the key as an absolute URI. Owning the interop settles
// both, and lets one naming policy serve every platform. See SecretStoreNaming.
internal static class OsSecretStore
{
    // Read-only, and namespaced away from every real key, so probing can never disturb a stored secret.
    private const string ProbeKey = "aurena.store-probe";

    /// <summary>
    ///     The secret store for this machine, or an in-memory stand-in when it has none. Never throws: the
    ///     caller is a DI factory, so a throw here is a dead app at startup — and running without persisted
    ///     secrets (the user re-enters a NAS password) is a working app, where refusing to start is not.
    /// </summary>
    internal static ISecretStore Create(ILogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            // Credential Manager is part of Windows, so there is no "is it there" question to ask.
            logger.LogInformation("Secrets are stored in Windows Credential Manager.");
            return new WindowsCredentialStore();
        }

        if (OperatingSystem.IsLinux())
        {
            // The one platform with no store it can count on: a headless box or a container has no keyring
            // at all, and libsecret loads happily with nothing behind org.freedesktop.secrets — so a read
            // is the only honest test.
            if (IsUsable(new SecretServiceStore(), logger, out var secretService))
            {
                logger.LogInformation("Secrets are stored in the session keyring (Secret Service).");
                return secretService;
            }

            logger.LogWarning(
                "No usable keyring, so secrets will be stored UNENCRYPTED under {Directory}.",
                AurenaPaths.SecretsDirectory);
            return new PlaintextSecretStore();
        }

        if (OperatingSystem.IsMacOS())
        {
            if (IsUsable(new MacKeychainStore(), logger, out var keychain))
            {
                logger.LogInformation("Secrets are stored in the macOS keychain.");
                return keychain;
            }

            // A keychain locked in a session that cannot prompt (ssh, a launchd job) is the one macOS case
            // with nothing to fall back to: there is no equivalent of the Linux plaintext file, and
            // inventing one would quietly downgrade a platform that normally has real protection.
            logger.LogError(
                "The macOS keychain is unavailable, so secrets will be kept in memory for this run only "
                + "and must be re-entered after a restart.");
            return new InMemorySecretStore();
        }

        logger.LogError(
            "No credential store is available for this platform, so secrets will be kept in memory for "
            + "this run only and must be re-entered after a restart.");
        return new InMemorySecretStore();
    }

    /// <summary>
    ///     Whether a store actually answers on this machine.
    /// </summary>
    internal static bool IsUsable(ISecretStore candidate, ILogger logger, out ISecretStore store)
    {
        store = candidate;

        try
        {
            candidate.Get(ProbeKey);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The {Store} secret store is unusable in this session.", candidate.GetType().Name);
            return false;
        }
    }
}
