// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The generic loudness-analysis node's typed template (§7). It carries the tracks to analyse, grouped so
///     each group's shared album gain can be computed from the whole group at once. Everything is a primitive
///     or a typed id — the node names no domain concept, so a plugin (album, retro, …) builds one when it
///     submits a background-analysis workflow even though the node lives in the engine.
/// </summary>
public sealed record AnalyseLoudnessNodeParameters(
    ImmutableArray<LoudnessAnalysisGroup> Groups) : IWorkflowNodeParameters
{
    /// <summary>The logical name the engine registers the loudness-analysis node under.</summary>
    public const string NodeName = "analyse-loudness";
}

/// <summary>
///     A set of tracks analysed together so their shared album figures (album gain/peak, denormalised onto each
///     track) are computed across the whole set — an album for file sources, a single multi-subsong file for
///     retro. Named generically on purpose: the engine never learns the group is an "album".
///     <paramref name="SourceId" /> owns the tracks (the loudness store's key) and is carried, not re-derived.
///     <paramref name="Label" /> is optional display metadata the producing plugin fills so the Scan tab can
///     show the analysed group as a found-list row; null when the run has no found-list to feed (the engine
///     carries it opaquely and never interprets it).
/// </summary>
public sealed record LoudnessAnalysisGroup(
    SourceId SourceId,
    ImmutableArray<LoudnessAnalysisTrack> Tracks,
    LoudnessGroupLabel? Label = null);

/// <summary>
///     How to present an analysed group in the Scan tab's found list — the media pool it belongs to plus the
///     row's source label, title, subtitle and path. Pure display data (generic ids and strings, no domain
///     concept): the plugin building the group fills it, the engine passes it through, the host renders it.
/// </summary>
public sealed record LoudnessGroupLabel(
    MediaPoolId PoolId,
    string Source,
    string Name,
    string Subtitle,
    string RelativePath);

/// <summary>
///     One track to analyse: its id (the store key), the decodable file to measure, and its duration (the weight
///     used when combining track loudness into the album gain).
/// </summary>
public sealed record LoudnessAnalysisTrack(TrackId TrackId, string FilePath, TimeSpan Duration);

/// <summary>
///     The pool-scoped loudness node's template: the media pools whose tracks should be deep-analysed (the user's
///     per-pool Scan-tab selection). Unlike <see cref="AnalyseLoudnessNodeParameters" />, it carries no groups —
///     the node gathers them from the registered <see cref="ILoudnessGroupSource" />s when it runs, after the
///     scan it follows has reconciled the pools, so freshly-scanned tracks are included. Only pool ids cross the
///     boundary, so the host can build and submit it without naming any plugin's domain.
/// </summary>
public sealed record PoolLoudnessAnalysisNodeParameters(
    ImmutableArray<MediaPoolId> Pools) : IWorkflowNodeParameters
{
    /// <summary>The logical name the engine registers the pool-scoped loudness-analysis node under.</summary>
    public const string NodeName = "analyse-pool-loudness";
}