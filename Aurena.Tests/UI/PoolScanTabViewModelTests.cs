// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.Hosts.Scan;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Tests.UI;

// A pool's two jobs (walk its files / analyse its loudness) each toggle independently, with the tab's master
// checkbox derived over them: ticked while either job is on, cleared once both are off, and re-ticking a job
// checks it again. Everything is on by default.
public sealed class PoolScanTabViewModelTests
{
    private static PoolScanTabViewModel Tab() => new(MediaPoolId.Generate(), "Pool", ["Albums"], []);

    private static PoolScanStepViewModel Step(string id, bool defaultOn = true) =>
        new(id, PackIconPhosphorIconsKind.Image, id, defaultOn, defaultOn);

    private static PoolScanTabViewModel TabWith(params PoolScanStepViewModel[] steps) =>
        new(MediaPoolId.Generate(), "Pool", ["Albums"], steps);

    [Fact]
    public void Rechecking_APool_RestoresADefaultOnStep_TheWayItRestoresTheFileScan()
    {
        var artwork = Step("artwork", defaultOn: true);
        var tab = TabWith(artwork);
        Assert.True(artwork.IsEnabled); // default on

        tab.IncludeInScan = false; // deselect the pool → every job off, including the step
        Assert.False(artwork.IsEnabled);

        tab.IncludeInScan = true; // reselect → the default-on step comes back, like the file scan does
        Assert.True(artwork.IsEnabled);
        Assert.True(tab.ScanFiles);
    }

    [Fact]
    public void Rechecking_APool_LeavesADefaultOffStepOff()
    {
        // A step that defaults off (a future opt-in one) stays off on reselect — only its default is restored.
        var optIn = Step("opt-in", defaultOn: false);
        var tab = TabWith(optIn);

        tab.IncludeInScan = false;
        tab.IncludeInScan = true;

        Assert.False(optIn.IsEnabled);
    }

    [Fact]
    public void LastScanned_IsHiddenUntilSet_ThenFormattedAsALocalDate()
    {
        var tab = Tab();
        Assert.False(tab.HasLastScanned);
        Assert.Equal(string.Empty, tab.LastScannedDisplay);

        var whenUtc = new DateTime(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);
        tab.LastScannedUtc = whenUtc;

        Assert.True(tab.HasLastScanned);
        // Formatted from the stored UTC into the user's local short date, followed by a bracketed relative phrase
        // ("(over N months)"). The exact phrase is now-dependent (covered by RelativeTimeTests), so assert the
        // stable date prefix and that a bracketed suffix is present.
        Assert.StartsWith($"Last scanned: {whenUtc.ToLocalTime():d} (", tab.LastScannedDisplay);
        Assert.EndsWith(")", tab.LastScannedDisplay);
    }

    [Fact]
    public void Add_AnIllustratedRow_IsListed_ButDoesNotCountTowardTheNewOrUpdatedTally()
    {
        var tab = Tab(); // one source: "Albums"

        tab.Add("Albums", "The Dark Side of the Moon", "Pink Floyd", "Floyd/DSOTM", MediaScanItemStatus.Illustrated);

        // The artwork row is listed in the found list…
        Assert.Single(tab.Items);
        Assert.Equal(1, tab.FoundCount);
        // …but the artwork sweep runs over albums the scan already counted, so it must not inflate the
        // New / Updated tally (exactly like an Analysed loudness row).
        Assert.Equal(0, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
        Assert.False(tab.HasNewOrUpdated);
    }

    [Fact]
    public void Add_AWarningRow_CountsTowardWarnings_NotTheNewOrUpdatedTally()
    {
        var tab = Tab(); // one source: "Albums"

        tab.Add("Albums", "GREG - Odyssey.mod", "No player for this format", "Mods/Groove/GREG - Odyssey.mod",
            MediaScanItemStatus.Warning);

        // Listed in the found list, and tallied as a warning — but never as a New / Updated found item.
        Assert.Single(tab.Items);
        Assert.Equal(1, tab.WarningCount);
        Assert.True(tab.HasWarnings);
        Assert.Equal(0, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
        Assert.False(tab.HasNewOrUpdated);
    }

    [Fact]
    public void Reset_ClearsTheWarningTally()
    {
        var tab = Tab();
        tab.Add("Albums", "bad.mod", "No player for this format", "x/bad.mod", MediaScanItemStatus.Warning);
        Assert.Equal(1, tab.WarningCount);
        Assert.True(tab.HasWarnings);

        tab.Reset();
        Assert.Equal(0, tab.WarningCount);
        Assert.False(tab.HasWarnings);
    }

    [Fact]
    public void Add_ManyTracksFromOneAlbum_CountOnceTowardTheNewOrUpdatedTally()
    {
        var tab = Tab(); // one source: "Albums"

        // The scanner streams one found row per changed *file*, but the tally is labelled "Albums" — so the
        // three tracks of one album are one album, not three. Both libraries key their group on the holding
        // directory (FindAlbumByLocationAsync / GetOrCreateCollection), so the row's path is the group.
        tab.Add("Albums", "Speak to Me", "The Dark Side of the Moon", "Pink Floyd/DSOTM/01.flac", MediaScanItemStatus.Added);
        tab.Add("Albums", "Breathe", "The Dark Side of the Moon", "Pink Floyd/DSOTM/02.flac", MediaScanItemStatus.Added);
        tab.Add("Albums", "On the Run", "The Dark Side of the Moon", "Pink Floyd/DSOTM/03.flac", MediaScanItemStatus.Updated);

        Assert.Equal(3, tab.FoundCount); // every changed file is still listed
        Assert.Equal(1, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
        Assert.True(tab.HasNewOrUpdated);
    }

    [Fact]
    public void Add_TracksFromDifferentAlbums_CountSeparately_EvenWhenTheAlbumsShareAName()
    {
        var tab = Tab();

        // Two directories are two albums — including a multi-disc release, which the album scanner genuinely
        // stores as one row per disc directory. Keying on the path (not the display name) is what keeps two
        // same-named albums by different artists from collapsing into one.
        tab.Add("Albums", "Track 1", "Greatest Hits", "Queen/Greatest Hits/01.flac", MediaScanItemStatus.Added);
        tab.Add("Albums", "Track 1", "Greatest Hits", "Abba/Greatest Hits/01.flac", MediaScanItemStatus.Added);

        Assert.Equal(2, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
    }

    [Fact]
    public void Reset_ClearsTheGroupTally_SoARescanCountsTheSameAlbumAgain()
    {
        var tab = Tab();
        tab.Add("Albums", "Speak to Me", "DSOTM", "Pink Floyd/DSOTM/01.flac", MediaScanItemStatus.Added);
        Assert.Equal(1, tab.SourceCounts.Single(s => s.Label == "Albums").Count);

        tab.Reset();
        Assert.Equal(0, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
        Assert.False(tab.HasNewOrUpdated);

        // The next scan must be able to count that same album again — a stale group set would swallow it.
        tab.Add("Albums", "Speak to Me", "DSOTM", "Pink Floyd/DSOTM/01.flac", MediaScanItemStatus.Added);
        Assert.Equal(1, tab.SourceCounts.Single(s => s.Label == "Albums").Count);
    }

    [Fact]
    public void ScanOnLoudnessOffByDefault_AndTheMasterIsTicked()
    {
        var tab = Tab();

        Assert.True(tab.ScanFiles);
        Assert.False(tab.AnalyseLoudness); // deep analysis is opt-in, off by default
        Assert.True(tab.IncludeInScan); // still included — the file scan is on
    }

    [Fact]
    public void TheMasterStaysTickedWhileEitherJobIsOn_AndClearsWhenBothAreOff()
    {
        var tab = Tab(); // scan on, loudness off
        Assert.True(tab.IncludeInScan);

        tab.ScanFiles = false;
        Assert.False(tab.IncludeInScan); // both off now — nothing to do

        tab.AnalyseLoudness = true;
        Assert.True(tab.IncludeInScan); // a job back on re-ticks the master
    }

    [Fact]
    public void TurningAJobBackOn_ReTicksTheMaster()
    {
        var tab = Tab();
        tab.ScanFiles = false;
        tab.AnalyseLoudness = false;
        Assert.False(tab.IncludeInScan);

        tab.AnalyseLoudness = true;

        Assert.True(tab.IncludeInScan);
    }

    [Fact]
    public void UncheckingTheMaster_TurnsBothJobsOff_AndCheckingItTurnsOnScanOnly()
    {
        var tab = Tab();
        tab.AnalyseLoudness = true; // start with both on

        tab.IncludeInScan = false;
        Assert.False(tab.ScanFiles);
        Assert.False(tab.AnalyseLoudness);

        // Checking includes the pool with the file scan on only — analysis stays the user's opt-in.
        tab.IncludeInScan = true;
        Assert.True(tab.ScanFiles);
        Assert.False(tab.AnalyseLoudness);
    }

    [Fact]
    public void ChangingAJob_RaisesTheMasterProperty()
    {
        var tab = Tab();
        var raised = new List<string?>();
        tab.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        tab.ScanFiles = false;

        // The checkbox binds to IncludeInScan, so it must be told when a job flips it.
        Assert.Contains(nameof(PoolScanTabViewModel.IncludeInScan), raised);
    }
}