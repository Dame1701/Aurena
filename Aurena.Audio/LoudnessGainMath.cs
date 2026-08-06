// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Models;

namespace Aurena.Audio;

// Pure playback-gain maths for the loudness stage: turns a track's stored loudness + the user's settings +
// the play mode into a dB gain, then a linear multiplier. Split from LoudnessGainCoordinator so all of it
// is exercisable without a bus or a live GStreamer pipeline.
internal static class LoudnessGainMath
{
    // The full playback gain (dB) for the now-playing track. Disabled → 0 dB (no change). Un-analysed
    // tracks carry no measurement, so they take the configured fallback (no peak is known, so clip-
    // prevention can't engage). An analysed track uses its album or track gain (see UseAlbumGain) plus the
    // pre-amp, capped by the stored peak when clip-prevention is on so a boost can't drive it into clipping.
    internal static double ComputeGainDb(Loudness? loudness, LoudnessSettings settings, TrackPlayMode playMode)
    {
        if (!settings.Enabled)
        {
            return 0.0;
        }

        if (loudness is null)
        {
            return settings.FallbackGainDb;
        }

        var useAlbum = UseAlbumGain(settings.Mode, playMode);
        var gainDb = (useAlbum ? loudness.AlbumGainDb : loudness.TrackGainDb) + settings.PreAmpDb;

        if (settings.PreventClipping)
        {
            var peak = useAlbum ? loudness.AlbumPeak : loudness.TrackPeak;
            gainDb = Math.Min(gainDb, MaxGainBeforeClipDb(peak));
        }

        return gainDb;
    }

    // Which stored gain applies. Track/Album force the choice; Auto follows play context — sequential
    // ("Normal") playback keeps album context (album gain, preserving the mastered inter-track balance),
    // Shuffle/Repeat break it, so each track is levelled independently by its own track gain.
    internal static bool UseAlbumGain(LoudnessGainMode mode, TrackPlayMode playMode)
        => mode switch
        {
            LoudnessGainMode.Track => false,
            LoudnessGainMode.Album => true,
            _ => playMode == TrackPlayMode.Normal
        };

    // The largest gain (dB) that keeps peak × gain within full scale. A non-positive peak (unknown/silent)
    // imposes no limit, so it returns +∞ and the caller's Min is a no-op.
    internal static double MaxGainBeforeClipDb(double peak)
        => peak > 0 ? -20.0 * Math.Log10(peak) : double.PositiveInfinity;

    // dB → linear amplitude multiplier (0 dB → 1.0). Guards a non-finite value to unity so a bad stored
    // gain can never silence or blow up playback.
    internal static float ToLinear(double gainDb)
    {
        var factor = Math.Pow(10.0, gainDb / 20.0);
        return double.IsFinite(factor) ? (float)factor : 1f;
    }
}
