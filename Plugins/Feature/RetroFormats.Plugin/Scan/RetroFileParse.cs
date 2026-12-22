// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Scan;

/// <summary>What reading one module file off the scan's serial lane concluded about it.</summary>
internal enum RetroParseOutcome
{
    /// <summary>The stored signature still matches the file on disk, so its rows are already current.</summary>
    Unchanged,

    /// <summary>The file could not be turned into any track (no agent, or load/init failed).</summary>
    Warning,

    /// <summary>The module was read: title, subsongs, durations and platform are all filled in.</summary>
    Parsed
}

// Everything reading one module file produced, ready for the scan's serial stage to stage into the DB.
//
// This is the seam that lets the scan use the machine: producing one of these is pure — a stat, the
// emulator parse, and (for .ay) the replay-based machine/beeper detection — touching no EF entity, no
// repository and no RetroScanState field the walk mutates, so RetroScanSession parses several files at
// once while every database write stays on one lane. Consequently it carries values and immutable arrays
// only; a live entity here would put the change tracker back on several threads.
internal sealed record RetroFileParse(
    RetroParseOutcome Outcome,
    string AbsolutePath,
    string RelativePath,
    long ModifiedTicks,
    long SizeBytes)
{
    /// <summary>
    ///     <see cref="RetroParseOutcome.Unchanged" />: the collection the stored signature pointed at, so the
    ///     apply stage can keep it alive against the orphan prune without re-deriving it.
    /// </summary>
    public RetroCollectionId? UnchangedCollectionId { get; init; }

    /// <summary>
    ///     <see cref="RetroParseOutcome.Warning" />: why the file yielded no tracks. Short — it reads in the
    ///     found-row's subtitle.
    /// </summary>
    public string? WarningReason { get; init; }

    /// <summary>The module's embedded title, or its file name when it has none. Names untitled subsongs.</summary>
    public string BaseName { get; init; } = string.Empty;

    /// <summary>One name per subsong, already resolved against <see cref="BaseName" />.</summary>
    public ImmutableArray<string> SubsongNames { get; init; } = [];

    /// <summary>One duration per subsong, positionally matching <see cref="SubsongNames" />.</summary>
    public ImmutableArray<TimeSpan> Durations { get; init; } = [];

    /// <summary>The machine the module targets — for .ay, resolved by replay rather than by extension.</summary>
    public ComputerPlatform Platform { get; init; }

    /// <summary>
    ///     Per subsong, whether it is ZX Spectrum 1-bit beeper music rather than AY-chip music (one .ay can
    ///     hold both). Empty for every format bar .ay; a subsong past its end is not beeper.
    /// </summary>
    public ImmutableArray<bool> BeeperBySubsong { get; init; } = [];

    /// <summary>The backing file's creation time, recorded on the rows this module adds.</summary>
    public DateTime DateAdded { get; init; }

    /// <summary>
    ///     Wall-clock this file's emulator parse took. Accumulated into the scan's diagnostics by the apply
    ///     stage rather than measured there, since the parse no longer runs on that lane.
    /// </summary>
    public long ParseMs { get; init; }

    /// <summary>Whether subsong <paramref name="index" /> is beeper music; false when unknown or out of range.</summary>
    public bool IsBeeper(int index) =>
        index >= 0 && index < BeeperBySubsong.Length && BeeperBySubsong[index];
}
