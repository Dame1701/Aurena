// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Audio.GStreamer.Native;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio.GStreamer;

internal sealed class GStreamerEqualiserController
{
    private readonly double[] _gains = new double[EqualiserSettings.BandCount];
    private readonly Lock _lock = new();
    private readonly ILogger<GStreamerEqualiserController> _logger;
    private readonly HashSet<GstElement> _registered = [];

    // The bands near Nyquist, whose designed curve is the one the bilinear transform warps. Only these
    // decide whether oversampling is worth its two conversions: a curve that leaves them alone has nothing
    // to correct, however dramatic it is lower down.
    private const int TopBandsAffectedByWarping = 2;

    public GStreamerEqualiserController(IMemoryMessageBus messageBus, EqualiserSettings settings,
        ILogger<GStreamerEqualiserController> logger)
    {
        _logger = logger;

        // Seed the saved curve so the first pipeline built at startup applies it (ApplyGains runs on
        // construction). Bypassed/Auto start flat — Auto's coordinator fills it in on the first track change.
        if (!settings.Bypassed && settings.Mode == EqualiserMode.Manual)
        {
            SetGains(settings.ManualGains);
        }

        messageBus.Subscribe<EqualiserBandChangedEvent>(OnBandChanged);
        messageBus.Subscribe<EqualiserGainsChangedEvent>(OnGainsChanged);
    }

    public void Register(GstElement? eq)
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

    // Bands are set under the same lock, so once this returns nothing touches the element again and the bridge
    // may release it.
    public void Unregister(GstElement? eq)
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

    /// <summary>
    ///     Whether the curve currently applied actually touches the bands the bilinear transform warps.
    ///     <para>
    ///         Raised whenever that answer changes, so the pipeline can bracket the equaliser only while
    ///         there is something to fix. A flat top end — the default, and every bypassed curve — needs
    ///         nothing, and neither does a curve that only shapes bass.
    ///     </para>
    /// </summary>
    public bool TopBandsAreShaped
    {
        get
        {
            lock (_lock)
            {
                return HasShapedTopBands();
            }
        }
    }

    public event Action? TopBandsShapedChanged;

    public void ApplyGains(GstElement? eq)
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

    private void OnGainsChanged(EqualiserGainsChangedEvent e)
    {
        bool topBandsChanged;
        lock (_lock)
        {
            var wasShaped = HasShapedTopBands();
            CopyGains(e.Gains.AsSpan());
            topBandsChanged = HasShapedTopBands() != wasShaped;
            foreach (var eq in _registered)
            {
                ApplyGains(eq);
            }
        }

        // Outside the lock: the handler reconfigures the bridge, which takes its own locks.
        if (topBandsChanged)
        {
            TopBandsShapedChanged?.Invoke();
        }
    }

    // Under _lock. A band is "shaped" at anything the user could have meant — the gains arrive as doubles
    // from a slider, so an exact zero is not something to rely on, but a tenth of a decibel is inaudible
    // and not worth two conversions.
    private bool HasShapedTopBands()
    {
        for (var i = _gains.Length - TopBandsAffectedByWarping; i < _gains.Length; i++)
        {
            if (i >= 0 && Math.Abs(_gains[i]) > 0.1)
            {
                return true;
            }
        }

        return false;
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

    private void OnBandChanged(EqualiserBandChangedEvent e)
    {
        if (e.BandIndex < 0 || e.BandIndex >= _gains.Length)
        {
            return;
        }

        lock (_lock)
        {
            _gains[e.BandIndex] = e.Gain;
            foreach (var eq in _registered)
            {
                SetBand(eq, e.BandIndex, e.Gain);
            }
        }
    }

    private void SetBand(GstElement? eq, int bandIndex, double gain)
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