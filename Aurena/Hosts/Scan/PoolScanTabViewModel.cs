// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.UI;
using ReactiveUI;

namespace Aurena.Hosts.Scan;

// One found row in a pool's scan tab. Source is the scanning plugin's label (Albums, Retro Collections, …)
// so a pool that holds both kinds of media reads clearly; IsAlternate drives the striping.
internal sealed record ScannedItem(
    string Source,
    string Name,
    string Subtitle,
    string RelativePath,
    MediaScanItemStatus Status,
    bool IsAlternate);

// A live "Albums 12" style tally for one scanning source within a pool. Seeded per registered scan
// consumer, so a new scanning plugin adds its own tally automatically.
internal sealed class PoolSourceCount(string label) : ReactiveObject
{
    public string Label { get; } = label;

    public int Count
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public void Increment()
    {
        Count++;
    }

    public void Reset()
    {
        Count = 0;
    }
}

// One tab in the Scan hub: everything a single media pool turned up during the current scan.
internal sealed class PoolScanTabViewModel : ViewModelBase
{
    public PoolScanTabViewModel(MediaPoolId poolId, string name, IEnumerable<string> sourceLabels)
    {
        PoolId = poolId;
        Name = name;
        SourceCounts = new ObservableCollection<PoolSourceCount>(
            sourceLabels.Select(label => new PoolSourceCount(label)));
    }

    public MediaPoolId PoolId { get; }

    // Settable so a pool rename can update the existing tab in place (the tabs are reconciled, not
    // rebuilt, to preserve found results across re-entering the Scan tab).
    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // A pool has two independent jobs, each its own toggle: reconcile its files against disk, and deep-analyse
    // its loudness (ReplayGain / EBU R128 measured from the audio). The file scan starts on; deep loudness
    // starts OFF — it decodes/synthesises every track, so it is opt-in, keeping the default Start a fast plain
    // scan. Either can be toggled independently — re-analyse loudness without re-walking the files, or scan
    // without the slower pass. Each raises IncludeInScan, the derived master below.
    public bool ScanFiles
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IncludeInScan));
        }
    } = true;

    public bool AnalyseLoudness
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IncludeInScan));
        }
    }

    // The tab-header checkbox: a derived master over the two jobs. It is ticked while either job is on, so it
    // clears by itself once both are turned off (nothing to do for this pool), and re-ticks the moment a job
    // is turned back on. Checking it includes the pool with just the file scan on — analysis stays a deliberate
    // opt-in the user adds per pool; unchecking skips the pool entirely, clearing both jobs.
    public bool IncludeInScan
    {
        get => ScanFiles || AnalyseLoudness;
        set
        {
            ScanFiles = value;
            if (!value)
            {
                AnalyseLoudness = false;
            }
        }
    }

    // True while the scan walk is currently inside this pool. Drives the tab title's breathing pulse so
    // the user can see which pool is being scanned. Set by the hub from MediaScanPoolStartedEvent and
    // cleared when the walk moves on to the next pool or the scan ends (including on cancellation).
    public bool IsActivelyScanning
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<ScannedItem> Items { get; } = [];

    // One tally per scanning source, in registration order, shown in the panel's stats row.
    public ObservableCollection<PoolSourceCount> SourceCounts { get; }

    public int FoundCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasResults));
        }
    }

    public bool HasResults => FoundCount > 0;

    // Drives the header's "New / updated:" tally band. Gated on the tallies themselves — not HasResults —
    // so a loudness-only run (which streams Analysed/Failed rows but finds nothing new) never shows a band
    // of zeroes; it appears the moment the file scan actually turns up a New or Updated item and hides again
    // on Reset.
    public bool HasNewOrUpdated => SourceCounts.Any(s => s.Count > 0);

    public void Add(string source, string itemName, string subtitle, string relativePath, MediaScanItemStatus status)
    {
        var isAlternate = Items.Count % 2 != 0;
        Items.Add(new ScannedItem(source, itemName, subtitle, relativePath, status, isAlternate));
        FoundCount = Items.Count;

        // The per-source tally counts what the scan *found* (New / Updated). An Analysed or Failed row is a
        // later loudness pass over an item already counted (or, in a loudness-only run, one the scan never
        // walked), so it doesn't add to the found tally — otherwise a scanned-then-analysed album counts twice.
        if (status is MediaScanItemStatus.Analysed or MediaScanItemStatus.Failed)
        {
            return;
        }

        // Tally against the matching source; an item from an unregistered source simply isn't counted.
        foreach (var sourceCount in SourceCounts.Where(s => s.Label == source))
        {
            sourceCount.Increment();
        }

        this.RaisePropertyChanged(nameof(HasNewOrUpdated));
    }

    public void Reset()
    {
        Items.Clear();
        FoundCount = 0;
        IsActivelyScanning = false;
        foreach (var sourceCount in SourceCounts)
        {
            sourceCount.Reset();
        }

        this.RaisePropertyChanged(nameof(HasNewOrUpdated));
    }
}