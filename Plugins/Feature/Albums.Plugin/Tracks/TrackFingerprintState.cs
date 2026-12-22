// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal enum TrackFingerprintStatus
{
    None,
    Running,
    Matched,
    LowConfidence,
    NoMatch,
    Failed
}

// What a track row shows of the fingerprint scan: its own spinner and result icon, and whether the album's
// scan is running (which disables the row's sidecar button). Bound from the row as Fingerprint.*; the scan
// writes it through the operations below, so a row is never left half-way between two of its states.
internal sealed class TrackFingerprintState : ReactiveObject
{
    public TrackFingerprintStatus Status
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowMatched));
            this.RaisePropertyChanged(nameof(ShowLowConfidence));
            this.RaisePropertyChanged(nameof(ShowFailed));
        }
    }

    // This row is being identified.
    public bool IsScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // The album's scan is running, so this row's sidecar editor is not available.
    public bool IsScanRunning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Tooltip
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool ShowMatched => Status == TrackFingerprintStatus.Matched;

    public bool ShowLowConfidence => Status == TrackFingerprintStatus.LowConfidence;

    public bool ShowFailed => Status is TrackFingerprintStatus.Failed or TrackFingerprintStatus.NoMatch;

    // Shows the result of a scan, or of a match read back from a saved sidecar.
    public void Show(TrackFingerprintStatus status, string tooltip)
    {
        Status = status;
        Tooltip = tooltip;
    }

    // Back to showing nothing, as before any scan.
    public void Clear()
    {
        Show(TrackFingerprintStatus.None, string.Empty);
        IsScanning = false;
    }

    // The scan has started and this row is waiting to be identified.
    public void BeginScan()
    {
        IsScanning = true;
        IsScanRunning = true;
    }

    // This row's result has arrived.
    public void Identified(TrackFingerprintStatus status, string tooltip)
    {
        IsScanning = false;
        Show(status, tooltip);
    }

    // The scan is over, however it ended.
    public void EndScan()
    {
        IsScanning = false;
        IsScanRunning = false;
    }
}
