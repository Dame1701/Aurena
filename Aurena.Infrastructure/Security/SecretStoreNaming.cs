// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Security;

// How an ISecretStore key becomes the identifier the OS store files the secret under. One policy for
// every platform: the Keychain's service name, libsecret's 'service' attribute and Windows Credential
// Manager's target name are all the same string, so a secret is addressed identically everywhere and
// the per-platform stores hold no naming opinions of their own.
internal static class SecretStoreNaming
{
    // Namespaces every entry so Aurena's secrets stay distinct from anything else on the machine
    // (e.g. git's own credentials, which sit under 'git:' in the same OS store).
    private const string Prefix = "aurena";

    // A key already identifies the secret uniquely, so the account slot is a fixed marker rather than
    // a second axis.
    internal const string Account = "aurena";

    // The one key the OS store actually holds: BlobSecretStore files every secret as a JSON map under it,
    // so a platform that grants access per entry (the macOS keychain) has a single entry to grant. Not a
    // dotted key like the real ones, and reserved — see the guard in BlobSecretStore.
    internal const string VaultKey = "vault";

    /// <summary>
    ///     The OS-store identifier for a secret key.
    /// </summary>
    /// <remarks>
    ///     The key is taken verbatim. Git Credential Manager derived this by parsing the key as an absolute
    ///     URI, which is right for GCM — its "service" is a git remote — and wrong for us: Aurena's keys are
    ///     bare dotted strings, so every Windows call threw <see cref="UriFormatException" /> before it
    ///     reached the OS. See <c>SecretStoreNamingTests</c>.
    /// </remarks>
    internal static string TargetFor(string key)
        => $"{Prefix}:{key}";
}