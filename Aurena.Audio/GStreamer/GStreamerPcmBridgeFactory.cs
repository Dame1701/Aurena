// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerPcmBridgeFactory
{
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;

    internal GStreamerPcmBridgeFactory(
        GStreamerRuntime runtime,
        GStreamerEqualiserController equaliserController,
        GStreamerSpectrumProcessor spectrumProcessor,
        ILogger<GStreamerPcmBridge> logger)
    {
        _ = runtime; // ensures Application.Init() and GLib loop are running
        _equaliserController = equaliserController;
        _spectrumProcessor = spectrumProcessor;
        _logger = logger;
    }

    public GStreamerPcmBridge Create(int sampleRate, int channelCount)
        => new(sampleRate, channelCount, _equaliserController, _spectrumProcessor, _logger);
}