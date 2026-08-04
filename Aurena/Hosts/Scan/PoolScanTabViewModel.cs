// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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

    // The tab-header checkbox: pools start included, so the default Start scans everything. Deselecting
    // a pool drops it from the next scan, letting the user re-scan just one pool without touching the
    // others' previous results.
    public bool IncludeInScan
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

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

    public void Add(string source, string itemName, string subtitle, string relativePath, MediaScanItemStatus status)
    {
        var isAlternate = Items.Count % 2 != 0;
        Items.Add(new ScannedItem(source, itemName, subtitle, relativePath, status, isAlternate));
        FoundCount = Items.Count;

        // Tally against the matching source; an item from an unregistered source simply isn't counted.
        foreach (var sourceCount in SourceCounts.Where(s => s.Label == source))
        {
            sourceCount.Increment();
        }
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
    }
}