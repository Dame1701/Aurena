// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Hosts.Scan;

namespace Aurena.Tests.UI;

// A pool's two jobs (walk its files / analyse its loudness) each toggle independently, with the tab's master
// checkbox derived over them: ticked while either job is on, cleared once both are off, and re-ticking a job
// checks it again. Everything is on by default.
public sealed class PoolScanTabViewModelTests
{
    private static PoolScanTabViewModel Tab() => new(MediaPoolId.Generate(), "Pool", ["Albums"]);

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
