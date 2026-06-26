// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Gst;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

internal sealed class GStreamerEqualizerController
{
    private readonly double[] _gains = new double[EqualizerSettings.BandCount];
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerEqualizerController> _logger;
    private readonly HashSet<Element> _registered = [];

    public GStreamerEqualizerController(IMemoryMessageBus messageBus, EqualizerSettings settings,
        ILogger<GStreamerEqualizerController> logger)
    {
        _logger = logger;

        // Seed the saved curve so the first pipeline built at startup applies it (ApplyGains runs on
        // construction). Bypassed/Auto start flat — Auto's coordinator fills it in on the first track change.
        if (!settings.Bypassed && settings.Mode == EqualizerMode.Manual)
        {
            SetGains(settings.ManualGains);
        }

        messageBus.Subscribe<EqualizerBandChangedEvent>(OnBandChanged);
        messageBus.Subscribe<EqualizerGainsChangedEvent>(OnGainsChanged);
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
                eq[GStreamerNames.Properties.Band(i)] = _gains[i];
            }
        }
    }

    private void OnGainsChanged(EqualizerGainsChangedEvent e)
    {
        List<Element> targets;
        lock (_lock)
        {
            CopyGains(e.Gains.AsSpan());
            targets = [.. _registered];
        }

        foreach (var eq in targets)
        {
            ApplyGains(eq);
        }
    }

    // Seed without taking the lock — only called from the constructor before any element is registered.
    private void SetGains(double[] gains)
    {
        CopyGains(gains);
    }

    private void CopyGains(ReadOnlySpan<double> gains)
    {
        var count = Math.Min(gains.Length, _gains.Length);
        for (var i = 0; i < count; i++)
        {
            _gains[i] = gains[i];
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
            eq[GStreamerNames.Properties.Band(bandIndex)] = gain;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[EQ] Failed to set band {BandIndex}", bandIndex);
        }
    }
}