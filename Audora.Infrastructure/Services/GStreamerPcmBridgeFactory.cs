// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Infrastructure.Services;

public sealed class GStreamerPcmBridgeFactory
{
    private readonly GStreamerEqualizerController _equalizerController;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;

    internal GStreamerPcmBridgeFactory(
        GStreamerRuntime runtime,
        GStreamerEqualizerController equalizerController,
        GStreamerSpectrumProcessor spectrumProcessor)
    {
        _ = runtime; // ensures Application.Init() and GLib loop are running
        _equalizerController = equalizerController;
        _spectrumProcessor = spectrumProcessor;
    }

    public GStreamerPcmBridge Create(int sampleRate, int channelCount)
    {
        return new GStreamerPcmBridge(sampleRate, channelCount, _equalizerController, _spectrumProcessor);
    }
}