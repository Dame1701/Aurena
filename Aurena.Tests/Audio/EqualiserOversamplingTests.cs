// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Audio.GStreamer;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// Oversampling the equaliser corrects a defect that only exists under two conditions at once: the curve
// has to be shaping the bands near Nyquist, and the bus has to be slow enough for the bilinear transform's
// warping to reach them. The pipeline decides it rather than the user, so what it decides is worth pinning.
//
// These cover the curve half, which is the half with a judgement in it. The rate half is a bound in
// GStreamerPcmBridge, exercised by the real-pipeline tests.
public sealed class EqualiserOversamplingTests
{
    private readonly SyncBus _bus = new();

    private GStreamerEqualiserController CreateController(EqualiserSettings? settings = null)
        => new(_bus, settings ?? new EqualiserSettings(),
            NullLogger<GStreamerEqualiserController>.Instance);

    private static ImmutableArray<double> Curve(params double[] gains)
    {
        var full = new double[EqualiserSettings.BandCount];
        for (var i = 0; i < gains.Length && i < full.Length; i++)
        {
            full[i] = gains[i];
        }

        return [..full];
    }

    // The top two bands, which is where the warping bites.
    private static ImmutableArray<double> TopBandCurve(double gain)
    {
        var full = new double[EqualiserSettings.BandCount];
        full[^1] = gain;
        return [..full];
    }

    [Fact]
    public void AFlatCurve_NeedsNoCorrection()
    {
        // The default, and every bypassed curve. There is no drawn curve for the transform to distort, so
        // bracketing the equaliser would buy two conversions and nothing else.
        var controller = CreateController();

        _bus.Publish(new EqualiserGainsChangedEvent(Curve(), "Off"));

        Assert.False(controller.TopBandsAreShaped);
    }

    [Fact]
    public void ACurveThatOnlyShapesBass_NeedsNoCorrection()
    {
        // A bass boost is nowhere near Nyquist, so it is applied as drawn whatever the rate.
        var controller = CreateController();

        _bus.Publish(new EqualiserGainsChangedEvent(Curve(6, 4, 2), "Bass"));

        Assert.False(controller.TopBandsAreShaped);
    }

    [Fact]
    public void ACurveThatShapesTheTopBands_NeedsCorrection()
    {
        var controller = CreateController();

        _bus.Publish(new EqualiserGainsChangedEvent(TopBandCurve(4), "Treble"));

        Assert.True(controller.TopBandsAreShaped);
    }

    [Fact]
    public void ATinyTopBandGain_IsNotWorthTwoConversions()
    {
        // Gains arrive as doubles from a slider, so an exact zero is not something to lean on — but a
        // tenth of a decibel is inaudible, and correcting it would cost more than it is worth.
        var controller = CreateController();

        _bus.Publish(new EqualiserGainsChangedEvent(TopBandCurve(0.05), null));

        Assert.False(controller.TopBandsAreShaped);
    }

    [Fact]
    public void TheAnswerChanging_IsAnnounced()
    {
        // The pipeline reconfigures on this, so it has to hear about it — and only when it actually
        // changes, since each announcement costs a caps renegotiation.
        var controller = CreateController();
        var announcements = 0;
        controller.TopBandsShapedChanged += () => announcements++;

        _bus.Publish(new EqualiserGainsChangedEvent(TopBandCurve(4), "Treble"));
        Assert.Equal(1, announcements);

        // Still shaped, differently — nothing to reconfigure.
        _bus.Publish(new EqualiserGainsChangedEvent(TopBandCurve(6), "Treble+"));
        Assert.Equal(1, announcements);

        _bus.Publish(new EqualiserGainsChangedEvent(Curve(), "Off"));
        Assert.Equal(2, announcements);
    }
}
