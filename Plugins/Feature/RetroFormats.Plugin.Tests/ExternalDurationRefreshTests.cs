// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Polycode.NostalgicPlayer.Agent.Player.Asap;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// Two formats take their durations from outside the file — SIDs from the HVSC song-length database, .ay
// tunes that declare no length from a configurable default — so the walk's unchanged-file skip would keep
// their stored durations stale for good once either input changes. These pin when the re-read is triggered,
// and that it costs only the formats that actually need it.
public sealed class ExternalDurationRefreshTests
{
    private static readonly MediaPoolId Pool = MediaPoolId.Generate();

    [Fact]
    public void AFirstHvscDetection_MakesSidsStale()
    {
        // The case that bit a consolidated pool: HvscPath was empty at the last scan and has just been found.
        var settings = Settled();
        settings.HvscPath = "/music/Retro/HVSC/C64Music";

        Assert.Equal([".sid"], ExternalDurationRefresh.StaleFormats(settings));
    }

    [Fact]
    public void AManuallyChangedHvscPath_MakesSidsStale()
    {
        var settings = Settled();
        settings.HvscPath = "/music/HVSC-81";

        Assert.Equal([".sid"], ExternalDurationRefresh.StaleFormats(settings));
    }

    [Fact]
    public void AChangedAyDefaultLength_MakesAyModulesStale()
    {
        // The setting's own comment says changing it "wants a rescan to refresh the library" — but the skip
        // meant that rescan silently did nothing, exactly as it did for SIDs.
        var settings = Settled();
        settings.DefaultAyLengthSeconds = 240;

        Assert.Equal([".ay"], ExternalDurationRefresh.StaleFormats(settings));
    }

    [Fact]
    public void AChangedAsapDefaultLength_MakesEveryPokeyFormatStale()
    {
        // ASAP claims 14 extensions, all sharing the one default, so all of them go stale together.
        var settings = Settled();
        settings.DefaultAsapLengthSeconds = 300;

        var stale = ExternalDurationRefresh.StaleFormats(settings);

        Assert.Contains(".sap", stale);
        Assert.Contains(".rmt", stale);
        Assert.DoesNotContain(".sid", stale);
        Assert.DoesNotContain(".ay", stale);
    }

    [Fact]
    public void TheAsapFormatList_TracksTheWorkersOwn()
    {
        // Named from AsapWorker rather than re-listed, so adding a format there cannot leave this behind.
        var settings = Settled();
        settings.DefaultAsapLengthSeconds = 300;

        Assert.Equal(
            AsapWorker.Extensions.Select(e => "." + e).Order(),
            ExternalDurationRefresh.StaleFormats(settings).Order());
    }

    [Fact]
    public void BothInputsChanging_MakesBothStale()
    {
        var settings = Settled();
        settings.HvscPath = "/music/HVSC-81";
        settings.DefaultAyLengthSeconds = 240;

        Assert.Equal([".sid", ".ay"], ExternalDurationRefresh.StaleFormats(settings));
    }

    [Fact]
    public void TheSteadyState_MakesNothingStale()
    {
        // Every ordinary re-scan keeps the cheap stat-and-skip over the whole collection.
        Assert.Empty(ExternalDurationRefresh.StaleFormats(Settled()));
    }

    [Fact]
    public void DroppingSignatures_ForgetsOnlyTheStaleFormats()
    {
        var signatures = Signatures(
            "C64Music/MUSICIANS/H/Hubbard_Rob/Commando.sid",
            "C64Music/MUSICIANS/H/Hubbard_Rob/Sanxion.SID",
            "AY/Spectrum/Fairlight.ay",
            "Mods/space_debris.mod");

        // Only the HVSC moved, so the .ay keeps its signature even though it is one of the two formats that
        // *can* go stale — staleness is per input, not per format-that-has-an-input.
        var dropped = ExternalDurationRefresh.DropSignatures(signatures, [".sid"]);

        // The extension is matched case-insensitively: HVSC ships a mix of .sid and .SID.
        Assert.Equal(2, dropped);
        Assert.Equal(
            ["AY/Spectrum/Fairlight.ay", "Mods/space_debris.mod"],
            signatures.Keys.Select(k => k.RelativePath).Order());
    }

    [Fact]
    public void DroppingSignatures_WithNothingStale_ChangesNothing()
    {
        var signatures = Signatures("AY/Spectrum/Fairlight.ay", "Mods/space_debris.mod");

        Assert.Equal(0, ExternalDurationRefresh.DropSignatures(signatures, []));
        Assert.Equal(2, signatures.Count);
    }

    [Fact]
    public void RecordingWhatWasScanned_SettlesBothInputs()
    {
        var settings = Settled();
        settings.HvscPath = "/music/HVSC-81";
        settings.DefaultAyLengthSeconds = 240;
        settings.DefaultAsapLengthSeconds = 300;

        Assert.True(ExternalDurationRefresh.RecordScanned(settings));

        // Settled: the next scan goes back to stat-and-skip rather than re-reading the same files again.
        Assert.Empty(ExternalDurationRefresh.StaleFormats(settings));
        Assert.False(ExternalDurationRefresh.RecordScanned(settings));
    }

    // A library already scanned against the current HVSC and AY default — the steady state.
    private static RetroFormatsSettings Settled() => new()
    {
        HvscPath = "/music/HVSC",
        LastScannedHvscPath = "/music/HVSC",
        DefaultAyLengthSeconds = 180,
        LastScannedDefaultAyLengthSeconds = 180,
        DefaultAsapLengthSeconds = 180,
        LastScannedDefaultAsapLengthSeconds = 180
    };

    private static Dictionary<(MediaPoolId PoolId, string RelativePath), RetroFileSignature> Signatures(
        params string[] relativePaths)
        => relativePaths.ToDictionary(
            path => (Pool, path),
            path => new RetroFileSignature(Pool, path, 1234L, 5678L, null));
}