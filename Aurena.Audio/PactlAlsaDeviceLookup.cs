// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

// Asks the sound server which card sits behind its default sink, so exclusive output opens the device the
// user is actually listening to rather than whichever card happens to be hw:0. Same `pactl` route as the
// rate reader, and the same bargain: no pactl, no answer, and the caller stays on the shared sink.
//
// Cached for the life of the lookup's answer only as long as the rate reader caches its own — a card can be
// unplugged, and a stale device string plays to nothing.
[SupportedOSPlatform("linux")]
internal sealed class PactlAlsaDeviceLookup(ILogger<PactlAlsaDeviceLookup> logger) : IAlsaDeviceLookup
{
    public string? DefaultSinkAlsaDevice()
    {
        try
        {
            var info = Pactl.Run(logger, "info");
            if (info is null)
            {
                return null;
            }

            var sink = PulseAudioOutput.ParseDefaultSink(info);
            var listing = Pactl.Run(logger, "list", "sinks");
            return listing is null ? null : PulseAudioOutput.ParseSinkAlsaDevice(listing, sink);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "pactl: could not tell which ALSA device the default sink uses");
            return null;
        }
    }
}
