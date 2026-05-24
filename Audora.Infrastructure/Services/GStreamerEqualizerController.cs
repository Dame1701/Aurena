// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MessageBus;
using Gst;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure.Services;

internal sealed class GStreamerEqualizerController
{
    private readonly double[] _gains = new double[10];
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerEqualizerController> _logger;
    private readonly HashSet<Element> _registered = [];

    public GStreamerEqualizerController(IMemoryMessageBus messageBus, ILogger<GStreamerEqualizerController> logger)
    {
        _logger = logger;
        messageBus.Subscribe<EqualizerBandChangedEvent>(OnBandChanged).BindToApplicationLifetime();
    }

    public void Register(Element? eq)
    {
        if (eq == null)
        {
            return;
        }

        lock (_lock)
        {
            _registered.Add(eq);
        }
    }

    public void Unregister(Element? eq)
    {
        if (eq == null)
        {
            return;
        }

        lock (_lock)
        {
            _registered.Remove(eq);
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

    private void OnBandChanged(EqualizerBandChangedEvent e)
    {
        if (e.BandIndex < 0 || e.BandIndex >= _gains.Length)
        {
            return;
        }

        List<Element> targets;
        lock (_lock)
        {
            _gains[e.BandIndex] = e.Gain;
            targets = [.. _registered];
        }

        foreach (var eq in targets)
        {
            SetBand(eq, e.BandIndex, e.Gain);
        }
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