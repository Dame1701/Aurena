// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerPcmBridgeFactory
{
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly IAudioSinkFactory _sinkFactory;
    private readonly GStreamerSpectrumProcessor _spectrumProcessor;

    internal GStreamerPcmBridgeFactory(
        GStreamerRuntime runtime,
        GStreamerEqualiserController equaliserController,
        GStreamerSpectrumProcessor spectrumProcessor,
        IAudioSinkFactory sinkFactory,
        ILogger<GStreamerPcmBridge> logger)
    {
        _ = runtime; // ensures Application.Init() and GLib loop are running
        _equaliserController = equaliserController;
        _spectrumProcessor = spectrumProcessor;
        _sinkFactory = sinkFactory;
        _logger = logger;
    }

    public GStreamerPcmBridge Create(PcmFormat busFormat, int fixedOutputRate)
        => new(busFormat, fixedOutputRate, _sinkFactory, _equaliserController, _spectrumProcessor, _logger);
}