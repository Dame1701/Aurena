// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

public sealed class GStreamerPcmBridgeFactory
{
    private readonly GStreamerEqualiserController _equaliserController;
    private readonly ILogger<GStreamerPcmBridge> _logger;
    private readonly IAudioSinkFactory _sinkFactory;
    private readonly IMemoryMessageBus _messageBus;

    internal GStreamerPcmBridgeFactory(
        GStreamerRuntime runtime,
        GStreamerEqualiserController equaliserController,
        IMemoryMessageBus messageBus,
        IAudioSinkFactory sinkFactory,
        ILogger<GStreamerPcmBridge> logger)
    {
        _ = runtime; // ensures GStreamer is initialised and the GLib loop is running
        _equaliserController = equaliserController;
        _messageBus = messageBus;
        _sinkFactory = sinkFactory;
        _logger = logger;
    }

    public GStreamerPcmBridge Create(PcmFormat busFormat, int fixedOutputRate, bool bitPerfect)
        => new(busFormat, fixedOutputRate, bitPerfect, _sinkFactory, _equaliserController, _messageBus,
            _logger);
}