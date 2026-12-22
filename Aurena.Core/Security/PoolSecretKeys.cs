// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Security;

// The OS-secret-store keys for a media pool's credentials. Derived from the pool's (stable, persisted) id
// rather than stored in a column, so the descriptor row never carries a secret reference and the key can't
// drift out of sync with the pool it belongs to. The password itself lives in ISecretStore under this key.
public static class PoolSecretKeys
{
    public static string Password(MediaPoolId poolId) => $"pool.{poolId}.password";
}