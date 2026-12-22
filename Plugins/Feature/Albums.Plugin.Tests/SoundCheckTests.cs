// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.Tests;

// Step 4 addendum: the pure Apple Sound Check (iTunNORM) → Loudness mapping. Sound Check is the only
// loudness data most iTunes-ripped libraries carry (no ReplayGain), so this is the free path for them.
public sealed class SoundCheckTests
{
    [Fact]
    public void FromITunNorm_null_or_blank_is_unanalysed()
    {
        Assert.Null(SoundCheck.FromITunNorm(null));
        Assert.Null(SoundCheck.FromITunNorm(""));
        Assert.Null(SoundCheck.FromITunNorm("   "));
    }

    [Fact]
    public void FromITunNorm_unity_value_is_zero_gain()
    {
        // 0x3E8 = 1000 on both channels → value/1000 = 1 → 0 dB.
        var loudness = SoundCheck.FromITunNorm(" 000003E8 000003E8 00000000 00000000 00000000");

        Assert.NotNull(loudness);
        Assert.Equal(0.0, loudness.TrackGainDb, 3);
    }

    [Fact]
    public void FromITunNorm_loud_track_needs_attenuation()
    {
        // 0x7D0 = 2000 → -10*log10(2) ≈ -3.01 dB. The louder (max) channel wins.
        var loudness = SoundCheck.FromITunNorm(" 000007D0 000003E8 00000000 00000000");

        Assert.NotNull(loudness);
        Assert.Equal(-3.0103, loudness.TrackGainDb, 3);
    }

    [Fact]
    public void FromITunNorm_quiet_track_needs_a_boost()
    {
        // 0x1F4 = 500 → -10*log10(0.5) ≈ +3.01 dB.
        var loudness = SoundCheck.FromITunNorm(" 000001F4 000001F4 00000000 00000000");

        Assert.NotNull(loudness);
        Assert.Equal(3.0103, loudness.TrackGainDb, 3);
    }

    [Fact]
    public void FromITunNorm_matches_a_real_iTunes_tag()
    {
        // The Division Bell / "Cluster One": fields 0x172 (370) and 0x148 (328) → max 370 → +4.32 dB.
        var loudness = SoundCheck.FromITunNorm(
            " 00000172 00000148 00002012 000022E9 00045A27 0004665F 000061A6 00005B6A 00047E00 00046676");

        Assert.NotNull(loudness);
        Assert.Equal(4.32, loudness.TrackGainDb, 2);
        // Sound Check is track-only: album figures mirror the track, peak defaults to full-scale.
        Assert.Equal(loudness.TrackGainDb, loudness.AlbumGainDb);
        Assert.Equal(1.0, loudness.TrackPeak);
    }

    [Fact]
    public void FromITunNorm_rejects_malformed_input()
    {
        Assert.Null(SoundCheck.FromITunNorm("not hex at all"));
        Assert.Null(SoundCheck.FromITunNorm(" 000003E8")); // only one field
        Assert.Null(SoundCheck.FromITunNorm(" 00000000 00000000")); // zero → undefined gain
    }
}