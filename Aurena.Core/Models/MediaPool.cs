// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public string ToAbsolute(string path)
        => FileUtilities.ToAbsolutePath(RootPath, path);

    public string ToRelative(string path)
        => FileUtilities.ToRelativePath(RootPath, path);
}