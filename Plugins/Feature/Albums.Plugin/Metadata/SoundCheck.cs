// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.Models;

namespace Albums.Plugin.Metadata;

// Maps Apple's Sound Check tag (iTunNORM) onto a Loudness — the free path for iTunes-ripped libraries,
// which carry no ReplayGain but almost always carry this. Sound Check is a different, semi-documented
// scheme (not ReplayGain, not EBU R128), so the mapping is best-effort: it recovers a usable track gain,
// which is what the badge and the tooltip show. Pure and self-contained so the parsing is unit-tested
// without a file or tag reader.
internal static class SoundCheck
{
    // Sound Check's nominal target is roughly -16.5 LUFS (it predates and differs from ReplayGain 2.0's
    // -18). The gain itself is reference-independent; this only fills the informational LUFS fields and
    // lets a later playback stage reconcile a Sound Check measurement against a ReplayGain one by their
    // stated references rather than assuming they share one.
    private const double NominalReferenceLufs = -16.5;

    // iTunNORM is ten space-separated 8-hex-digit fields; the first two are the left/right volume
    // adjustments in a 1000-based scale (1000 = no change). Null when the tag is absent or unparseable,
    // leaving the track unanalysed. Track-only: album gain mirrors the track and peak defaults to
    // full-scale (1.0), the conservative choice so clip-prevention never boosts a peak-less track.
    public static Loudness? FromITunNorm(string? iTunNorm)
    {
        if (!TryParseGainDb(iTunNorm, out var gainDb))
        {
            return null;
        }

        return new Loudness(
            gainDb, gainDb, 1.0, 1.0,
            NominalReferenceLufs - gainDb, NominalReferenceLufs, LoudnessOrigin.AppleSoundCheck);
    }

    // Gain from the louder of the two channels: dB = -10 * log10(value / 1000). A larger stored value
    // means a louder channel needing more attenuation, so the max gives the track's conservative gain.
    public static bool TryParseGainDb(string? iTunNorm, out double gainDb)
    {
        gainDb = 0;
        if (string.IsNullOrWhiteSpace(iTunNorm))
        {
            return false;
        }

        var fields = iTunNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (fields.Length < 2 || !TryHex(fields[0], out var left) || !TryHex(fields[1], out var right))
        {
            return false;
        }

        var value = Math.Max(left, right);
        if (value <= 0)
        {
            return false;
        }

        gainDb = -10.0 * Math.Log10(value / 1000.0);
        return true;

        static bool TryHex(string s, out long v)
        {
            return long.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
        }
    }
}