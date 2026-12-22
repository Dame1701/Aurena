// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Testing;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The one answer to "may anything alter the samples on their way out?", which every control that works by
// altering them binds to instead of working it out.
//
// It exists because the question was being answered in three places from two different sources, each with
// its own wording — and the next control to need it would have made four. A control has no business
// knowing which output mode is on; it needs to know whether it does anything, and what to say when it
// does not.
public sealed class AudioProcessingAvailabilityTests
{
    private readonly SyncBus _bus = new();

    private AudioProcessingAvailability Create(AudioOutputSettings? settings = null)
        => new(_bus, new ImmediateDispatcher(), settings ?? new AudioOutputSettings());

    [Fact]
    public void OrdinaryOutput_LeavesEverythingAvailable()
    {
        var availability = Create();

        Assert.True(availability.IsAvailable);
        Assert.Null(availability.UnavailableReason);
    }

    [Fact]
    public void BitPerfectOutput_SuspendsProcessing_AndSaysWhy()
    {
        var availability = Create();

        _bus.Publish(Reported(BitPerfectState.BitPerfect));

        Assert.False(availability.IsAvailable);
        Assert.NotNull(availability.UnavailableReason);
    }

    [Theory]
    [InlineData(BitPerfectState.BitPerfect)]
    [InlineData(BitPerfectState.Unaltered)]
    [InlineData(BitPerfectState.SystemConverting)]
    public void EveryOutcomeOfTheMode_SuspendsProcessing(BitPerfectState state)
    {
        // The three differ in what the *device* did, never in what the chain contains — which is nothing
        // that could alter a sample, in all three. A control disabled for one and live for another would
        // be the fader working depending on whether the DAC accepted a rate.
        var availability = Create();

        _bus.Publish(Reported(state));

        Assert.False(availability.IsAvailable);
    }

    [Fact]
    public void LeavingTheMode_GivesTheStagesBack()
    {
        var availability = Create();
        _bus.Publish(Reported(BitPerfectState.BitPerfect));

        _bus.Publish(Reported(BitPerfectState.Off));

        Assert.True(availability.IsAvailable);
        Assert.Null(availability.UnavailableReason);
    }

    [Fact]
    public void AControlBoundBeforeAnythingPlays_IsStillCorrect()
    {
        // The outcome is only reported once the pipeline reconfigures, which is after the first track
        // starts — but the transport is on screen from launch with its fader already dead. Seeded from the
        // setting for that gap, and overwritten by the first thing the pipeline actually reports.
        var availability = Create(new AudioOutputSettings { OutputRate = AudioOutputSettings.BitPerfect });

        Assert.False(availability.IsAvailable);
    }

    [Fact]
    public void ChangingAvailability_NotifiesBothOfTheThingsAViewBindsTo()
    {
        // Views bind IsAvailable to IsEnabled and UnavailableReason to the tooltip. A change that raised
        // only the first would disable a control and leave the old tooltip explaining nothing.
        var availability = Create();
        var raised = new List<string?>();
        ((INotifyPropertyChanged)availability).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _bus.Publish(Reported(BitPerfectState.BitPerfect));

        Assert.Contains(nameof(IAudioProcessingAvailability.IsAvailable), raised);
        Assert.Contains(nameof(IAudioProcessingAvailability.UnavailableReason), raised);
    }

    [Fact]
    public void ARepeatedReport_SaysNothing()
    {
        // The pipeline republishes on every rebuild — a track change, a device swap — and the mode is
        // usually unchanged across them. A property-changed storm on every track is how a binding-heavy
        // strip starts costing something.
        var availability = Create();
        _bus.Publish(Reported(BitPerfectState.BitPerfect));

        var raised = 0;
        ((INotifyPropertyChanged)availability).PropertyChanged += (_, _) => raised++;
        _bus.Publish(Reported(BitPerfectState.BitPerfect));

        Assert.Equal(0, raised);
    }

    private static AudioOutputFormatChangedEvent Reported(BitPerfectState state)
        => new(PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 44100, false, state);
}
