// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Streaming;
using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Integrations.Library;

// The retro plugin's IDecodableSourceProvider: synthesises a tune to PCM on demand so the streaming path can
// play it. GStreamer can't decode a SID/SAP/AY (they're programs, not audio), so this is the retro half of
// the workflow's retro-render → encode split, exposed as a live pull-stream — the encoder pulls PCM and the
// synthesis keeps pace via backpressure, so the client hears the tune as it plays rather than after a whole
// render. Mirrors how the offline RetroRenderNode drives the same renderer, minus the temp WAV.
internal sealed class RetroDecodableSourceProvider(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    RetroAgentRegistry agentRegistry,
    RetroFormatsSettings settings) : IDecodableSourceProvider
{
    public SourceId SourceId => RetroTrack.Source;

    public async Task<PcmStream> OpenPcmStreamAsync(string trackId, CancellationToken cancellationToken)
    {
        if (!TrackId.TryParse(trackId, out var id))
        {
            throw new InvalidOperationException($"'{trackId}' is not a track id.");
        }

        RetroTrack track;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<RetroContext>();
            track = await context.Tracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException($"No retro track {trackId}.");
        }

        var path = mediaPoolService.ResolvePath(track);
        if (track.Duration <= TimeSpan.Zero)
        {
            // The renderer refuses an unknown length (there is nothing to tell it when to stop); surface the
            // same reason here rather than producing a silently truncated or endlessly looping stream.
            throw new InvalidOperationException(
                $"'{Path.GetFileName(path)}' (subsong {track.SubsongIndex}) has no known length to render — "
                + "check the HVSC song-lengths path in Retro settings.");
        }

        // Agents resolve their worker factory through the bootstrap; Initialize is idempotent and cheap, so
        // the provider stands on its own rather than assuming the library has already loaded.
        NostalgicPlayerBootstrap.Initialize(settings);
        var agent = agentRegistry.CreateAgent(path)
                    ?? throw new InvalidOperationException($"No retro agent can play '{path}'.");

        // Normal priority (not the AboveNormal playback default): there is no audio callback to underrun here —
        // the encoder pulls, and the appsrc queue absorbs jitter — so it needn't preempt the UI.
        var provider = new RetroPcmProvider(agent, path, track.SubsongIndex,
            stereoSeparation: settings.StereoSeparation, renderPriority: ThreadPriority.Normal);
        var stream = new RetroPcmStream(provider, track.Duration);
        return new PcmStream(stream.SampleRate, stream.ChannelCount, stream);
    }
}