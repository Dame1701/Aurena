// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Services;

// Whether we let GStreamer decode mp3 with mpg123.
//
// libmpg123 does its CPU-feature detection per decoder instance, unsynchronised: every mpg123_new()
// installs a process-wide SIGILL handler and sigsetjmps into one global jmpbuf, with no once-guard and no
// lock. Two threads creating mp3 decoders at the same moment race that buffer and the longjmp lands on a
// foreign context — measured here as a hard SIGBUS at 3 threads and up, where one thread doing the same
// work 900 times is clean. mpg123audiodec ships at rank primary (256), so decodebin picks it by default.
//
// The fix is to take it out of autoplugging, but only when something else can decode mp3: an app that
// cannot play mp3 at all would be a far worse bug than a race, so "no alternative" means "keep mpg123".
[Collection(Mp3DecoderRank.Collection)]
public sealed class Mp3DecoderHardeningTests
{
    [Fact]
    public void Mpg123_is_demoted_when_something_else_can_decode_mp3()
    {
        Assert.True(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: true, alternatives: ["atdec", "avdec_mp3float"], featureRankOverride: null));
    }

    // The whole point of the gate. Where mpg123 is the only mp3 decoder installed — a Linux box without
    // gst-libav, say — demoting it would leave every mp3 in the library unplayable.
    [Fact]
    public void Mpg123_is_kept_when_it_is_the_only_mp3_decoder()
    {
        Assert.False(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: true, alternatives: [], featureRankOverride: null));
    }

    [Fact]
    public void Nothing_to_demote_when_mpg123_is_not_installed()
    {
        Assert.False(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: false, alternatives: ["avdec_mp3float"], featureRankOverride: null));
    }

    // GST_PLUGIN_FEATURE_RANK is GStreamer's own way to pin a rank, and it is how this very decision gets
    // tested by hand. Ours must not silently overrule it, or the escape hatch doesn't work.
    [Theory]
    [InlineData("mpg123audiodec:PRIMARY")]
    [InlineData("mpg123audiodec:256")]
    [InlineData("avdec_mp3:NONE,mpg123audiodec:PRIMARY")]
    [InlineData("  mpg123audiodec:primary  ")]
    public void An_operator_who_pinned_the_rank_wins(string featureRank)
    {
        Assert.False(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: true, alternatives: ["atdec"], featureRankOverride: featureRank));
    }

    // ...but an override about some other factory says nothing about mpg123, so it must not block us.
    [Theory]
    [InlineData("avdec_mp3:PRIMARY")]
    [InlineData("")]
    [InlineData("vaapidecodebin:NONE,atdec:PRIMARY")]
    public void An_override_naming_other_factories_does_not_block_the_demotion(string featureRank)
    {
        Assert.True(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: true, alternatives: ["atdec"], featureRankOverride: featureRank));
    }

    // A factory whose name merely contains "mpg123audiodec" as a substring is a different factory.
    [Fact]
    public void A_similarly_named_factory_is_not_mistaken_for_mpg123()
    {
        Assert.True(Mp3DecoderHardening.ShouldDemote(
            mpg123Present: true, alternatives: ["atdec"], featureRankOverride: "mpg123audiodec2:PRIMARY"));
    }

    // End to end against the real registry: after hardening, decodebin must not be able to pick mpg123.
    // Environment-gated like the other real-GStreamer tests (see the DYLD note in
    // GStreamerPcmBridgeOutputRateTests).
    [Fact]
    public void Against_the_real_registry_mpg123_stops_being_autoplugged()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var alternatives = Mp3DecoderHardening.FindMp3Decoders()
            .Where(name => name != Mp3DecoderHardening.Mpg123FactoryName)
            .ToList();

        if (alternatives.Count == 0)
        {
            return; // This box has only mpg123 — the policy is to keep it, covered by the unit test above.
        }

        var restore = Mp3DecoderHardening.RankOf(Mp3DecoderHardening.Mpg123FactoryName);
        try
        {
            Mp3DecoderHardening.Apply(NullLogger.Instance, featureRankOverride: null);

            // Rank 0 is GST_RANK_NONE: still constructible by name, never chosen by decodebin.
            Assert.Equal(0u, Mp3DecoderHardening.RankOf(Mp3DecoderHardening.Mpg123FactoryName));
        }
        finally
        {
            if (restore is { } rank)
            {
                Mp3DecoderHardening.SetRank(Mp3DecoderHardening.Mpg123FactoryName, rank);
            }
        }
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
