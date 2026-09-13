// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Asks the sound server what rate the default sink is running at, through `pactl`.
//
// PulseAudio and PipeWire both answer it — PipeWire ships the same command through its Pulse compatibility
// layer — and between them that is every desktop Linux worth targeting. Either way the rate matters for the
// same reason it does on the other two platforms: the server resamples what it is given into the rate the
// sink runs at, so a stream at any other rate is converted before the hardware hears it.
//
// Shelling out rather than binding libpulse: the answer is one short line of text, the binding would be an
// async main-loop API behind a synchronous question, and the codebase already talks to the OS this way for
// mounting and the trash. A box without pactl reports 0 — unknown — which every caller already handles.
[SupportedOSPlatform("linux")]
internal sealed class LinuxOutputDeviceRate(ILogger<LinuxOutputDeviceRate> logger) : IOutputDeviceRate
{
    // Unlike the macOS and Windows queries, this one costs a process launch. Callers ask on every track
    // change, so the answer is held briefly: long enough that a burst of questions costs one pair of
    // launches, short enough that changing the sink's rate is picked up by the track after next at worst.
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private int _cachedRate;
    private DateTime _cachedAt = DateTime.MinValue;

    // Nothing to write: PulseAudio fixes its sink rate at daemon start-up. The rate is reached instead by
    // going around the server — opening the ALSA device directly at it — see RateControl and
    // LinuxAudioSinkFactory.
    public bool TrySetSampleRate(int sampleRate) => false;

    // Empty, so the picker offers the common hardware rates instead. What the card underneath the sound
    // server accepts would need libasound to enumerate, and the answer arrives anyway when the device is
    // opened: a rate it will not take fails, playback falls back to the server, and the read-out says so.
    public IReadOnlyList<int> SupportedSampleRates() => [];

    // Never moves the device, so it has nothing to put back.
    public void RestoreOriginalRate()
    {
    }

    // PulseAudio notifies through `pactl subscribe`, which means holding a child process open for the
    // life of the app to watch for one rarely-changing number. Not yet judged worth it; the rate is re-read
    // at the moments the caller already re-reads it.
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public AudioDeviceRateControl RateControl => AudioDeviceRateControl.RequiresExclusiveOutput;

    public int CurrentSampleRate()
    {
        lock (_lock)
        {
            if (DateTime.UtcNow - _cachedAt < CacheFor)
            {
                return _cachedRate;
            }
        }

        var rate = Query();

        lock (_lock)
        {
            _cachedRate = rate;
            _cachedAt = DateTime.UtcNow;
        }

        return rate;
    }

    private int Query()
    {
        try
        {
            var info = Pactl.Run(logger, "info");
            if (info is null)
            {
                return 0;
            }

            var sink = PulseAudioOutput.ParseDefaultSink(info);
            var rate = PulseAudioOutput.ParseSinkRate(Pactl.Run(logger, "list", "sinks", "short") ?? string.Empty, sink);

            // The sink's own rate is the real answer; the server's default is what is left when the default
            // sink has gone away between the two calls, which is better than reporting nothing.
            return rate > 0 ? rate : PulseAudioOutput.ParseDefaultSpecificationRate(info);
        }
        catch (Exception ex)
        {
            // No pactl on the box, no server running, no permission — all ordinary, none worth a throw at a
            // caller that only wants to draw a readout.
            logger.LogDebug(ex, "pactl: could not read the default sink's sample rate");
            return 0;
        }
    }

}
