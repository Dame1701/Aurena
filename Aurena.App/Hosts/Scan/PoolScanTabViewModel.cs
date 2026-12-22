// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Humanizer;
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
//
// Counts distinct *groups*, not rows: a scanner streams one found row per changed file, so tallying rows
// would make "Albums: 12" mean twelve tracks and merely restate the found list's length. The group is the
// directory holding the file, which is exactly how both libraries identify one — albums are looked up by
// location (IAlbumReader.FindAlbumByLocationReadOnlyAsync) and retro collections are keyed on (directory, pool)
// (RetroScanService.GetOrCreateCollection) — so the count matches what the library actually stores, and two
// same-named albums by different artists stay two.
internal sealed class PoolSourceCount(string label) : ReactiveObject
{
    private readonly HashSet<string> _groups = [];

    public string Label { get; } = label;

    public int Count
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The group a found row belongs to, named by the directory of its pool-relative path. Separators are
    // normalised because a pool-relative path can carry either, and a file at the pool root groups under
    // the empty key (its own valid group — the root is one album / one collection).
    public static string GroupKeyFor(string relativePath)
    {
        var normalised = relativePath.Replace('\\', '/');
        var lastSeparator = normalised.LastIndexOf('/');
        return lastSeparator < 0 ? string.Empty : normalised[..lastSeparator];
    }

    public void AddToGroup(string groupKey)
    {
        if (_groups.Add(groupKey))
        {
            Count = _groups.Count;
        }
    }

    public void Reset()
    {
        _groups.Clear();
        Count = 0;
    }
}

// One tab in the Scan hub: everything a single media pool turned up during the current scan.
internal sealed class PoolScanTabViewModel : ViewModelBase
{
    public PoolScanTabViewModel(MediaPoolId poolId, string name, IEnumerable<string> sourceLabels,
        IReadOnlyList<PoolScanStepViewModel> postScanSteps)
    {
        PoolId = poolId;
        Name = name;
        SourceCounts = new ObservableCollection<PoolSourceCount>(sourceLabels.Select(label => new PoolSourceCount(label)));
        PostScanSteps = postScanSteps;

        // A contributed step toggling on/off changes whether the pool has work to do, so it feeds the master
        // (steps are already seeded to their stored/default state before this, so wiring here never echoes).
        foreach (var step in PostScanSteps)
        {
            step.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PoolScanStepViewModel.IsEnabled))
                {
                    this.RaisePropertyChanged(nameof(IncludeInScan));
                }
            };
        }
    }

    public MediaPoolId PoolId { get; }

    // The contributed post-scan steps' per-pool toggles (artwork, …), shown after the two fixed toggles. Empty
    // when no plugin contributes one. Fixed for the tab's life — a rename reconciles the tab in place, keeping
    // these and their state across re-entering the Scan tab.
    public IReadOnlyList<PoolScanStepViewModel> PostScanSteps { get; }

    // Settable so a pool rename can update the existing tab in place (the tabs are reconciled, not
    // rebuilt, to preserve found results across re-entering the Scan tab).
    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // When this pool was last scanned (UTC), or null if never — from the persisted pool, refreshed as the tabs
    // reconcile. Shown as "Last scanned: …" in the header while idle so the user knows how current the library is.
    public DateTime? LastScannedUtc
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(LastScannedDisplay));
            this.RaisePropertyChanged(nameof(HasLastScanned));
        }
    }

    public bool HasLastScanned => LastScannedUtc is not null;

    // The stamp shown in the header: the local short date (the value is stored UTC) plus Humanizer's "how long
    // ago" in brackets — "Last scanned: 01/03/2026 (3 days ago)". The date fixes the fact; the relative phrase
    // makes freshness readable at a glance. Recomputed each time the tabs reconcile (on activation / after a
    // scan). SQLite reads a DateTime back as Unspecified kind, so pin it to UTC before converting/humanizing —
    // otherwise ToLocalTime would treat the UTC value as already-local and Humanize would mis-measure the age.
    public string LastScannedDisplay
    {
        get
        {
            if (LastScannedUtc is not { } stored)
            {
                return string.Empty;
            }

            var utc = DateTime.SpecifyKind(stored, DateTimeKind.Utc);
            return $"Last scanned: {utc.ToLocalTime():d} ({utc.Humanize(dateToCompareAgainst: DateTime.UtcNow)})";
        }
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

    // The tab-header checkbox: a derived master over every job — the file scan, the loudness pass, and any
    // contributed post-scan step (artwork). It is ticked while any job is on, so it clears by itself once they
    // are all off (nothing to do for this pool) and re-ticks the moment one is turned back on. Checking it
    // includes the pool with just the file scan on — the other jobs stay their own per-pool opt-in; unchecking
    // skips the pool entirely, clearing every job.
    public bool IncludeInScan
    {
        get => ScanFiles || AnalyseLoudness || PostScanSteps.Any(s => s.IsEnabled);
        set
        {
            ScanFiles = value;
            // Reselecting restores each contributed step to its own default (artwork, default-on, comes back with
            // the file scan); deselecting clears every job so the pool sits out entirely. Loudness stays its own
            // opt-in either way — reselecting never forces the slower analysis back on.
            foreach (var step in PostScanSteps)
            {
                step.IsEnabled = value && step.DefaultOn;
            }

            if (!value)
            {
                AnalyseLoudness = false;
            }
        }
    }

    // Which phase of the scan is currently touching this pool — each breathes its own per-pool toggle in the
    // tab strip so the user can see not just which pool but which job is running: the file walk (the
    // magnifying-glass toggle) and the deep-loudness pass (the waveform toggle). At most one is true at a time
    // — the two phases run in sequence. Set by the hub from the pool-started / group-started events and cleared
    // when work moves on or the scan ends (including on cancellation); both feed IsActivelyScanning below.
    public bool IsScanningFiles
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsActivelyScanning));
        }
    }

    public bool IsAnalysingLoudness
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsActivelyScanning));
        }
    }

    // True while either phase is touching this pool — drives the tab title's breathing pulse (the whole pool is
    // "active" regardless of which phase is running, where the per-job toggles above show which one).
    public bool IsActivelyScanning => IsScanningFiles || IsAnalysingLoudness;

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

    // Count of files the scan could not read (no player / load failure), surfaced as amber Warning rows. Its
    // own tally beside the New / Updated counts, so a run that turns up nothing new but hits unreadable files
    // still reports them rather than reading as a silent, empty scan.
    public int WarningCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasWarnings));
        }
    }

    public bool HasWarnings => WarningCount > 0;

    // Tracks the deep-loudness pass has measured in this pool since the current run started (or, for a run
    // adopted at launch, since the app started tracking it). Counts tracks, not the group rows in the list —
    // a resumed sweep's progress bar reads against the pool's whole total, so without this there is nothing
    // that says how much *this* run got through. Deliberately run-scoped: the found list it sits under is
    // never persisted either, and the footer's caption says as much.
    public int AnalysedTrackCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasAnalysedTracks));
        }
    }

    public bool HasAnalysedTracks => AnalysedTrackCount > 0;

    // Drives the footer's "New / updated:" tally band. Gated on the tallies themselves — not HasResults —
    // so a loudness-only run (which streams Analysed/Failed rows but finds nothing new) never shows a band
    // of zeroes; it appears the moment the file scan actually turns up a New or Updated item and hides again
    // on Reset. (The band's height is held by an invisible spacer, so hiding the tallies never collapses it.)
    public bool HasNewOrUpdated => SourceCounts.Any(s => s.Count > 0);

    public void Add(string source, string itemName, string subtitle, string relativePath, MediaScanItemStatus status)
    {
        var isAlternate = Items.Count % 2 != 0;
        Items.Add(new ScannedItem(source, itemName, subtitle, relativePath, status, isAlternate));
        FoundCount = Items.Count;

        // A Warning row (a file the scan could not read) counts on its own tally, not the found one.
        if (status is MediaScanItemStatus.Warning)
        {
            WarningCount++;
            return;
        }

        // The per-source tally counts what the scan *found* (New / Updated). An Analysed / Failed /
        // Illustrated row is a later pass (loudness, or the artwork sweep) over an item the scan did not
        // necessarily find, so it doesn't add to the found tally — otherwise a loudness-only or artwork-only
        // run, which streams those rows over albums nothing changed in, would report them as newly found.
        if (status is MediaScanItemStatus.Analysed or MediaScanItemStatus.Failed or MediaScanItemStatus.Illustrated)
        {
            return;
        }

        // Tally against the matching source; an item from an unregistered source simply isn't counted.
        // Rows arrive per changed file, so they fold into their group (album / retro collection) — a second
        // track from an album already counted adds a row to the list but not to the tally.
        var groupKey = PoolSourceCount.GroupKeyFor(relativePath);
        foreach (var sourceCount in SourceCounts.Where(s => s.Label == source))
        {
            sourceCount.AddToGroup(groupKey);
        }

        this.RaisePropertyChanged(nameof(HasNewOrUpdated));
    }

    // One measured group: its "Analysed" row, plus the tracks it measured on this run's tally. The count comes
    // from the group (which commits as a unit) rather than the row, because a group is many tracks.
    public void AddAnalysedGroup(string source, string name, string subtitle, string relativePath, int trackCount)
    {
        Add(source, name, subtitle, relativePath, MediaScanItemStatus.Analysed);
        AnalysedTrackCount += trackCount;
    }

    // Clears just this run's analysed-track tally, for a pool whose found list is deliberately kept (a
    // loudness-only run leaves the last scan's rows in place — see ScanHubViewModel.StartScanAsync).
    public void ResetAnalysedTracks()
    {
        AnalysedTrackCount = 0;
    }

    public void Reset()
    {
        Items.Clear();
        FoundCount = 0;
        WarningCount = 0;
        AnalysedTrackCount = 0;
        IsScanningFiles = false;
        IsAnalysingLoudness = false;
        foreach (var step in PostScanSteps)
        {
            step.IsActive = false;
        }
        foreach (var sourceCount in SourceCounts)
        {
            sourceCount.Reset();
        }

        this.RaisePropertyChanged(nameof(HasNewOrUpdated));
    }
}