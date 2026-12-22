// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

/// <summary>
///     Well-known workflow exclusivity resource keys shared across assemblies, so two workflows that must not
///     overlap agree on the same key string without each hardcoding a magic literal the other can't see (§9).
///     The engine only ever compares keys for equality (see <c>WorkflowResourceKey</c>), so the value is
///     arbitrary — what matters is that every workflow contending for the resource uses the same one.
/// </summary>
public static class WorkflowResourceKeys
{
    /// <summary>
    ///     The media-library scan / artwork lane: held by the host's library-scan workflow and by the Album
    ///     tab's standalone artwork sweep, so the two never walk the library or fetch the same cover art at
    ///     once (a concurrent sweep would re-derive the same missing-art set and race to write the same files).
    ///     The value is kept as <c>"scan"</c> for continuity with workflow rows already persisted under it.
    /// </summary>
    public const string MediaLibraryScan = "scan";
}