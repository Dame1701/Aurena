// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroMediaPlayerEngine(ILogger<RetroMediaPlayerEngine> logger,
    RetroAgentRegistry registry,
    IPcmBusFormat busFormat,
    RetroFormatsSettings settings,
    IMemoryMessageBus messageBus) : PcmProviderEngineBase
{

    public IReadOnlySet<string> Extensions => registry.Extensions;

    public override bool IsSeeking => (Provider as RetroPcmProvider)?.IsFastForwarding == true;

    public override void Load(ITrack track)
    {
        DisposeProvider(SetActiveProvider(null, null));

        var agent = registry.CreateAgent(track.FilePath);
        if (agent is null)
        {
            logger.LogWarning("No retro agent found for '{Path}'", track.FilePath);
            UpdateState(PlayerState.NoMedia);
            return;
        }

        // Synthesis renders at whatever rate it is asked for rather than resampling afterwards, so the
        // bus rate is handed straight to the emulator. A higher rate is a genuine quality gain here —
        // SID and POKEY waveforms are hard-edged and alias badly at 44.1 kHz — not just a bigger number.
        var requested = busFormat.Requested;

        RetroPcmProvider host;
        try
        {
            host = new RetroPcmProvider(agent, track.FilePath, track.SubsongIndex,
                requested.SampleRate, requested.ChannelCount,
                settings.StereoSeparation, requested.SampleFormat, logger: logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load retro track '{Path}'", track.FilePath);
            UpdateState(PlayerState.NoMedia);
            return;
        }

        SetActiveProvider(host, track);
        host.StartRendering();

        // Let the render thread build a lead before we report the tune ready: the shared sink starts
        // pulling the moment playback begins, so handing it an unprimed (empty) buffer surfaces as a
        // stuttery opening fraction of a second. Bounded, and off the audio thread.
        host.WaitUntilPrimed();
        UpdateState(PlayerState.Paused);

        // The source end of the transport's signal-chain readout. A tune has a format but no recording: it
        // is synthesised at whatever rate the bus asks for, so there is no native rate or bit depth to
        // report and none is invented. The extension is the name the user knows the format by.
        messageBus.Publish(new PlayingSourceFormatChangedEvent(
            track.Id,
            AudioSourceFormat.Synthesised(FormatName(track.FilePath), requested.ChannelCount)));
    }

    public override void Play()
    {
        if (Provider is not RetroPcmProvider host)
        {
            return;
        }

        host.StartRendering();
        UpdateState(PlayerState.Playing);
    }

    public override void Pause()
    {
        if (Provider is not RetroPcmProvider host)
        {
            return;
        }

        host.StopRendering();
        UpdateState(PlayerState.Paused);
    }

    public override void Stop()
    {
        DisposeProvider(SetActiveProvider(null, null));
        UpdateState(PlayerState.NoMedia);
    }

    protected override void DisposeProvider(IPcmSampleProvider? provider)
    {
        (provider as RetroPcmProvider)?.Dispose();
    }

    private static string FormatName(string filePath)
        => Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant();

    // Seeking to the very start restarts the sound from scratch rather than seeking the grid.
    protected override bool OnSeekRequested(float positionPercent)
    {
        if (positionPercent != 0f)
        {
            return false;
        }

        (Provider as RetroPcmProvider)?.RestartSound(ActiveTrack?.SubsongIndex ?? 0);
        return true;
    }

    protected override bool CanReportPosition()
        => (Provider as RetroPcmProvider)?.IsFastForwarding != true;

    // No OnProviderEndReached override: end-of-stream must NOT declare PlayerState.NoMedia. The base
    // raises PlaybackFinished and the routing engine drives the swap/stop. Setting NoMedia here (while
    // this is still the active engine) leaked a "transport disabled / VU + position frozen" state to the
    // UI on a gapless or repeat advance — the album engine never did this, which is why only retro broke.
}