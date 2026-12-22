// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

/// <summary>
///     What kind of storage a <see cref="MediaPool" /> points at. <see cref="LocalFolder" /> is the
///     original (and default) kind — a directory on this machine; the network kinds are shares Aurena mounts
///     itself from credentials in the OS secret store. Persisted as its name, so the set can grow without
///     renumbering.
/// </summary>
public enum PoolKind
{
    /// <summary>A directory on the local filesystem — the original pool kind. Behaviour is unchanged.</summary>
    LocalFolder,

    /// <summary>An SMB/CIFS network share.</summary>
    Smb,

    /// <summary>An NFS export.</summary>
    Nfs
}