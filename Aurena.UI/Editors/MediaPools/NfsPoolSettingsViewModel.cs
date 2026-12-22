// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;

namespace Aurena.UI.Editors;

/// <summary>
///     Settings body for an NFS pool: a host and an export path. NFS auth is host-based (no per-user
///     credential entered here), so it adds nothing to the shared host/share fields beyond its kind.
/// </summary>
public sealed class NfsPoolSettingsViewModel(IShareMounter shareMounter, ISecretStore secretStore)
    : NetworkPoolSettingsViewModel(shareMounter, secretStore)
{
    public override PoolKind Kind => PoolKind.Nfs;
}