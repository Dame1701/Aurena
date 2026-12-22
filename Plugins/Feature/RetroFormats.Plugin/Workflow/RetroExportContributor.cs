// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Workflow;

/// <summary>
///     Retro's half of a collection export (docs/workflow-engine-plan.md §12.7, R4). A SID/MOD/AY tune is
///     synthesised in-process by the vendored NostalgicPlayer, not decoded by GStreamer, so it has to be
///     <i>produced</i> to a WAV before the shared <c>encode</c> node can read it — this contributes the
///     <c>retro-render</c> node that does so, and the scratch paths that node produces for the encode to consume.
///     <para>
///         The submitter never names any of this: it asks whoever owns the collection for a contribution and
///         receives a built node whose parameters stay <c>internal</c> here (§17.3). No RetroFormats.dll → no
///         contributor → a retro collection cannot be exported and the menu entry is simply absent.
///     </para>
/// </summary>
internal sealed class RetroExportContributor(IMediaPoolService mediaPoolService) : ICollectionExportContributor
{
    public bool CanContribute(TrackCollection collection) => collection is RetroTrackCollection;

    // A retro tune must be synthesised by NostalgicPlayer before anything can read it, wherever it lives — so
    // a retro track that landed in a playlist is one this contributor would have to produce, even though the
    // playlist is not a RetroTrackCollection. That is what lets the export drop it from an unclaimed playlist
    // (no retro-render node runs there) rather than feed an undecodable .sid to the encode.
    public bool Produces(ITrack track) => track is RetroTrack;

    /// <summary>
    ///     Refuses the export when any tune has no known length. A zero duration does not mean "short" — it
    ///     means the length was never established (usually an unconfigured HVSC song-lengths path, or an AY
    ///     file with no length in its header), and rendering an arbitrary length produces silently wrong audio.
    ///     Both causes are the user's to fix, so the export names the count rather than guessing (§12.7).
    /// </summary>
    public string? DescribeExportBlock(IReadOnlyList<ITrack> tracks)
    {
        var unknown = tracks.Count(t => t.Duration <= TimeSpan.Zero);
        return unknown == 0
            ? null
            : $"{unknown} {(unknown == 1 ? "tune has" : "tunes have")} no known length — check the HVSC "
              + "song-lengths path in Retro settings.";
    }

    public CollectionExportContribution Prepare(IReadOnlyList<ITrack> tracks, string scratchDirectory)
    {
        var items = ImmutableArray.CreateBuilder<RetroRenderRequest>(tracks.Count);
        var sourcePaths = ImmutableArray.CreateBuilder<string>(tracks.Count);

        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];

            // The WAV is named by position, not by source: one .sid backs several subsong rows, so a
            // file-based name would collide. This is also why retro cannot ship a copy-only export — a copy
            // has nowhere to put the subsong (§12.7).
            var wavPath = Path.Combine(scratchDirectory, $"{i:D3}.wav");

            items.Add(new RetroRenderRequest(
                mediaPoolService.ResolvePath(track), track.SubsongIndex, track.Duration, wavPath));
            sourcePaths.Add(wavPath);
        }

        return new CollectionExportContribution(
            [new WorkflowNodeDefinition(RetroRenderNode.LogicalName, new RetroRenderNodeParameters(items.ToImmutable()))],
            sourcePaths.ToImmutable());
    }
}