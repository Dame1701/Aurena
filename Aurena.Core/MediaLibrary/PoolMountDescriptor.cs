// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.MediaLibrary;

/// <summary>
///     Everything an <see cref="IShareMounter" /> needs to mount a network pool — the pool's stable identity,
///     never its (transient) mount point. The password is deliberately absent: the mounter fetches it from the
///     OS secret store under the pool's own key (see <c>PoolSecretKeys</c>), so a credential is never carried
///     around in a value object.
/// </summary>
public sealed record PoolMountDescriptor(
    MediaPoolId PoolId,
    PoolKind Kind,
    string Host,
    string ShareOrExport,
    string? Username);