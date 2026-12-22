// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Security;

// Stable identifiers under which secrets are stored in ISecretStore. The string is the persisted key,
// so it must never change once shipped — changing it orphans the stored secret. Host-owned secrets
// live here; a plugin keeps the keys for its own secrets internal to itself.
public static class SecretKeys
{
    public static class Smtp
    {
        public const string Password = "smtp.password";
    }
}