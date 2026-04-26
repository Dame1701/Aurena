// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MessageBus;
using Gst;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerEqualizerController
{
    private readonly ILogger<GStreamerEqualizerController> _logger;
    private readonly double[] _gains = new double[10];
    private readonly Lock _lock = new();
    private Element? _current;
    private Element? _next;

    public GStreamerEqualizerController(IMemoryMessageBus messageBus, ILogger<GStreamerEqualizerController> logger)
    {
        _logger = logger;
        messageBus.Subscribe<EqualizerBandChangedEvent>(OnBandChanged).BindToApplicationLifetime();
    }

    public void SetCurrent(Element? eq)
    {
        lock (_lock)
        {
            _current = eq;
        }
    }

    public void SetNext(Element? eq)
    {
        lock (_lock)
        {
            _next = eq;
        }
    }

    public void ApplyGains(Element? eq)
    {
        if (eq == null)
        {
            return;
        }

        lock (_lock)
        {
            for (var i = 0; i < _gains.Length; i++)
            {
                eq[$"band{i}"] = _gains[i];
            }
        }
    }

    public void PromoteNext()
    {
        lock (_lock)
        {
            _current = _next;
            _next = null;
        }
    }

    public void ClearNext()
    {
        lock (_lock)
        {
            _next = null;
        }
    }

    private void OnBandChanged(EqualizerBandChangedEvent e)
    {
        if (e.BandIndex < 0 || e.BandIndex >= _gains.Length)
        {
            return;
        }

        Element? current, next;
        lock (_lock)
        {
            _gains[e.BandIndex] = e.Gain;
            current = _current;
            next = _next;
        }

        SetBand(current, e.BandIndex, e.Gain);
        SetBand(next, e.BandIndex, e.Gain);
    }

    private void SetBand(Element? eq, int bandIndex, double gain)
    {
        if (eq == null)
        {
            return;
        }

        try
        {
            eq[$"band{bandIndex}"] = gain;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[EQ] Failed to set band {BandIndex}", bandIndex);
        }
    }
}
