// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Diagnostics.CodeAnalysis;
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
    ///     Builds GCM's credential store, choosing a Linux backing store first. Returns <c>null</c> when GCM
    ///     cannot be built at all — it needs a <c>git</c> on the path before it binds any store, and a
    ///     Flatpak sandbox (or a Linux box without git installed) has none. The caller is a DI factory, so
    ///     every failure here must come back as a value; a throw is a dead app.
    /// </summary>
    /// <remarks>
    ///     The store factory is a seam: GCM binds and validates its backing store lazily, so the failure
    ///     modes handled here only surface as a throw from a real machine's keyring — untestable otherwise.
    /// </remarks>
    internal static ICredentialStore? Create(
        string storeNamespace, ILogger logger, Func<string, ICredentialStore> createStore)
    {
        var configured = Environment.GetEnvironmentVariable(StoreVariable);
        var choice = Choose(
            OperatingSystem.IsLinux(),
            configured,
            IsGraphicalSession(
                Environment.GetEnvironmentVariable("DISPLAY"),
                Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")),
            libsecretPresent: NativeLibrary.TryLoad("libsecret-1.so.0", out _));

        // Off Linux GCM binds the Keychain / Credential Manager, both of which are always present — so the
        // only way this fails is GCM itself failing to build, which TryUse reports rather than throws.
        if (choice is null && !OperatingSystem.IsLinux())
        {
            return TryUse(storeNamespace, "OS default", createStore, logger, out var osStore) ? osStore : null;
        }

        if (choice is not null)
        {
            Environment.SetEnvironmentVariable(StoreVariable, choice);
        }

        // On Linux Choose only declines when the variable already names a store, so one of the two is
        // always a name.
        var selected = choice ?? configured!;
        if (selected != Plaintext && TryUse(storeNamespace, selected, createStore, logger, out var store))
        {
            return store;
        }

        Environment.SetEnvironmentVariable(StoreVariable, Plaintext);
        logger.LogWarning(
            "No usable keyring, so secrets will be stored UNENCRYPTED under ~/.gcm/store. Set {Variable} to override.",
            StoreVariable);

        // Plaintext is a file, so the probe is near-free — and it is the one that catches a GCM that cannot
        // be built at all (no git on the path), which no choice of backing store can rescue.
        return TryUse(storeNamespace, Plaintext, createStore, logger, out var plaintextStore)
            ? plaintextStore
            : null;
    }

    /// <summary>
    ///     Whether this session can reach a desktop keyring, from the two display variables. Mirrors GCM's
    ///     own <c>PosixSessionManager.IsDesktopSession</c>, which gates 'secretservice' on either being set —
    ///     a Wayland session with Xwayland off has a working keyring and no <c>DISPLAY</c>.
    /// </summary>
    internal static bool IsGraphicalSession(string? display, string? waylandDisplay)
        => !string.IsNullOrWhiteSpace(display) || !string.IsNullOrWhiteSpace(waylandDisplay);

    // GCM binds its backing store lazily and validates it on first use, so only a real read proves the
    // store answers. Three things fail that way: a desktop that ships libsecret with no keyring daemon
    // behind it, a GCM_CREDENTIAL_STORE inherited from a shell that set it for *git* — 'secretservice'
    // on a box now reached over SSH, 'gpg' with no initialised pass store — and no `git` on the path at
    // all, which fails in the factory itself (GCM builds a CommandContext before any store). All would
    // otherwise throw during DI construction and take the app down at startup. Falling back downgrades a
    // deliberate choice to unencrypted storage, hence the warning: a broken store the user picked is
    // still broken.
    private static bool TryUse(
        string storeNamespace,
        string selected,
        Func<string, ICredentialStore> createStore,
        ILogger logger,
        [NotNullWhen(true)] out ICredentialStore? store)
    {
        try
        {
            store = createStore(storeNamespace);
            store.Get(ProbeKey, ProbeKey);
            logger.LogInformation("Secrets are stored in the {Store} credential store.", selected);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The {Store} credential store is unusable in this session.", selected);
            store = null;
            return false;
        }
    }

    /// <summary>
    ///     The store to select, or <c>null</c> to leave GCM's own choice alone. Split from the environment
    ///     it reads so the policy can be tested without one.
    /// </summary>
    internal static string? Choose(bool isLinux, string? configured, bool graphicalSession, bool libsecretPresent)
    {
        // Off Linux GCM already defaults well; and an explicit choice — including 'none' or 'gpg', which
        // we would never pick — is the user's to keep. Keeping it is not trusting it: Create still probes
        // the store before handing it out.
        if (!isLinux || !string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        // Plaintext is the deliberate fallback over 'cache'/'none': a headless appliance that silently
        // forgets its NAS password on every restart is the worse failure.
        return graphicalSession && libsecretPresent ? SecretService : Plaintext;
    }
}
