// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Abstractions;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroMediaPlayerEngine : PcmProviderEngineBase
{
    private readonly ILogger<RetroMediaPlayerEngine> _logger;
    private readonly RetroAgentRegistry _registry;
    private readonly RetroFormatsSettings _settings;

    public RetroMediaPlayerEngine(
        ILogger<RetroMediaPlayerEngine> logger,
        RetroAgentRegistry registry,
        RetroFormatsSettings settings)
    {
        _logger = logger;
        _registry = registry;
        _settings = settings;
    }

    public IReadOnlySet<string> Extensions => _registry.Extensions;

    public override bool IsSeeking => (Provider as RetroPcmProvider)?.IsFastForwarding == true;

    public override void Load(ITrack track)
    {
        DisposeProvider(SetActiveProvider(null, null));

        var agent = _registry.CreateAgent(track.FilePath);
        if (agent is null)
        {
            _logger.LogWarning("No retro agent found for '{Path}'", track.FilePath);
            UpdateState(PlayerState.NoMedia);
            return;
        }

        RetroPcmProvider host;
        try
        {
            host = new RetroPcmProvider(agent, track.FilePath, track.SubsongIndex,
                stereoSeparation: _settings.StereoSeparation);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load retro track '{Path}'", track.FilePath);
            UpdateState(PlayerState.NoMedia);
            return;
        }

        SetActiveProvider(host, track);
        UpdateState(PlayerState.Paused);
        host.StartRendering();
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
    {
        return (Provider as RetroPcmProvider)?.IsFastForwarding != true;
    }

    // No OnProviderEndReached override: end-of-stream must NOT declare PlayerState.NoMedia. The base
    // raises PlaybackFinished and the routing engine drives the swap/stop. Setting NoMedia here (while
    // this is still the active engine) leaked a "transport disabled / VU + position frozen" state to the
    // UI on a gapless or repeat advance — the album engine never did this, which is why only retro broke.
}
