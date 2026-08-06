// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

public sealed class MediaPool : IMediaPoolSortable
{
    public MediaPoolId Id { get; set; } = MediaPoolId.Generate();
    public string RootPath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    // The pool's remembered Scan-tab choices. Whether to walk its files for new/changed media — on by
    // default, since a plain scan is always wanted.
    public bool ScanFiles { get; set; } = true;

    // Whether to deep-analyse the pool's loudness after scanning. Nullable on purpose: null means "not chosen
    // yet", which the Scan tab resolves to a sensible default (on for an audio pool, off otherwise); a concrete
    // value is a choice the user made and it wins from then on.
    public bool? AnalyseLoudness { get; set; }

    public string ToAbsolute(string path)
        => FileUtilities.ToAbsolutePath(RootPath, path);

    public string ToRelative(string path)
        => FileUtilities.ToRelativePath(RootPath, path);
}