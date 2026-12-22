// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

public sealed class MediaPool : IMediaPoolSortable
{
    public MediaPoolId Id { get; set; } = MediaPoolId.Generate();

    // What the pool points at. LocalFolder (the default) is a directory on this machine; the network kinds
    // are shares Aurena mounts itself. A pool's stable identity is its kind + descriptor, never RootPath,
    // which for a network kind is only the current mount point (filled in at activation).
    public PoolKind Kind { get; set; } = PoolKind.LocalFolder;

    public string RootPath { get; set; } = string.Empty;

    // Network-share connection details — the pool's stable identity for a network kind. Null for a
    // LocalFolder pool. The password is never here: it lives in the OS secret store under a per-pool key
    // (see PoolSecretKeys), so the descriptor can persist freely without leaking a credential.
    public string? Host { get; set; }
    public string? ShareOrExport { get; set; }
    public string? Username { get; set; }

    // The pool's remembered Scan-tab choices. Whether to walk its files for new/changed media — on by
    // default, since a plain scan is always wanted.
    public bool ScanFiles { get; set; } = true;

    // Whether to deep-analyse the pool's loudness after scanning. Nullable on purpose: null means "not chosen
    // yet", which the Scan tab resolves to a sensible default (on for an audio pool, off otherwise); a concrete
    // value is a choice the user made and it wins from then on.
    public bool? AnalyseLoudness { get; set; }

    // Each contributed post-scan step's on/off choice for this pool, keyed by the step's stable id (an opaque
    // map — Core names no plugin feature). A step absent from the map means "not chosen yet", which the Scan tab
    // resolves to the step's own default (the artwork sweep, for one, defaults on); a stored value is the user's
    // choice and wins from then on. Empty for a pool the user has never toggled a step on.
    public Dictionary<string, bool> PostScanSteps { get; set; } = new();

    // When this pool's files were last walked by a scan (UTC), or null if never. Stamped by the scan coordinator
    // for each pool it actually reaches, so the Scan tab can show "Last scanned: …" when idle. Distinct from any
    // scan choice above — this is a record of what happened, not a setting.
    public DateTime? LastScannedUtc { get; set; }

    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public string ToAbsolute(string path)
        => FileUtilities.ToAbsolutePath(RootPath, path);

    public string ToRelative(string path)
        => FileUtilities.ToRelativePath(RootPath, path);
}