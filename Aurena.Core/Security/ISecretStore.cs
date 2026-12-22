// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Security;

// Storage for a single app secret keyed by a stable string, backed by the OS credential store
// (macOS Keychain / Windows Credential Manager / Linux Secret Service). Public because the host and
// several plugins (Subsonic, Podcast, Albums) resolve their own secrets out-of-assembly; the backing
// implementation stays internal to Aurena.Infrastructure.
public interface ISecretStore
{
    // The stored secret for the key, or null when nothing is stored.
    string? Get(string key);

    // Stores (or replaces) the secret for the key. A null-or-empty value clears any existing secret,
    // so a blanked field never leaves a stale secret behind.
    void Set(string key, string? value);

    // Removes any secret stored for the key. A no-op when nothing is stored.
    void Delete(string key);
}