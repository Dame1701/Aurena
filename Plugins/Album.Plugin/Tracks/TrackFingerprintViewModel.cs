// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Windows.Input;
using Album.Plugin.MediaScan;
using Aurena.Core;
using Avalonia.Threading;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The fingerprint-scan workflow of the metadata editor, split out of AlbumMetadataEditorViewModel: owns
// the scan's cancellation token and progress readout, drives MusicBrainz identification across the
// album's tracks, and writes the resolved outcome back through the shared TrackEditSession. Touches the
// rest of the editor only through that session (whose IsLocked it raises while a scan runs, so every
// mutating edit command is disabled) and the host's track list.
internal sealed class TrackFingerprintViewModel : ReactiveObject
{
    private readonly IDispatcher _dispatcher;
    private readonly TrackEditSession _editSession;
    private readonly ITrackFingerprintCoordinator _fingerprintCoordinator;
    private readonly IAlbumEditorHost _host;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly ITrackIdentificationService _trackIdentificationService;
    private CancellationTokenSource? _cts;

    public TrackFingerprintViewModel(
        IAlbumEditorHost host,
        TrackEditSession editSession,
        IDispatcher dispatcher,
        IMediaPoolService mediaPoolService,
        ITrackFingerprintCoordinator fingerprintCoordinator,
        ITrackIdentificationService trackIdentificationService)
    {
        _host = host;
        _editSession = editSession;
        _dispatcher = dispatcher;
        _mediaPoolService = mediaPoolService;
        _fingerprintCoordinator = fingerprintCoordinator;
        _trackIdentificationService = trackIdentificationService;

        RunCommand = ReactiveCommand.CreateFromTask(RunAsync, this.WhenAnyValue(x => x.IsRunning, r => !r));
        CancelCommand = ReactiveCommand.Create(Cancel, this.WhenAnyValue(x => x.IsRunning));
    }

    public ICommand RunCommand { get; }

    public ICommand CancelCommand { get; }

    public bool IsRunning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsIndeterminate));

            // A running scan is the one thing that currently locks editing, so it drives the session's
            // single lock that every mutating command observes.
            _editSession.IsLocked = value;
        }
    }

    public int Progress
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsIndeterminate));
        }
    }

    public int Total
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsIndeterminate => IsRunning && Progress == 0;

    public string CurrentTrackName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public void Cancel()
    {
        _cts?.Cancel();
    }

    private async Task RunAsync()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _trackIdentificationService.ClearCache();

        IsRunning = true;
        Progress = 0;
        CurrentTrackName = "Starting scan...";

        try
        {
            var trackPaths = PrepareTracksForScan();
            Total = Math.Max(1, trackPaths.Count);

            var pathToVm = trackPaths.ToDictionary(x => x.AbsPath, x => x.Vm);
            var results = await ScanTracksAsync(trackPaths, pathToVm, ct);

            ct.ThrowIfCancellationRequested();

            var winner = await PickWinnerAsync(trackPaths, results);

            // Build inputs from the results dictionary (populated synchronously) rather than
            // vm.FingerprintRecording, which is set via dispatcher.Post and may not have run yet.
            var inputs = AlbumEditOperations.BuildScanInputs(trackPaths, results);
            var outcome = await _fingerprintCoordinator.ResolveOutcomeAsync(winner, inputs, ct);
            AlbumEditOperations.ApplyFingerprintOutcome(outcome, _editSession, pathToVm);
        }
        catch (OperationCanceledException)
        {
            // Cancelled — leave partial results visible.
        }
        finally
        {
            Progress = Total;
            CurrentTrackName = string.Empty;
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
            foreach (var vm in _host.Tracks)
            {
                vm.IsFingerprintScanning = false;
                vm.IsScanRunning = false;
            }
        }
    }

    // Resets each track's fingerprint badge and marks the pooled ones as scanning, returning the
    // (view model, absolute path) pairs to scan in disc/track order. Tracks whose media pool is missing
    // are flagged failed and excluded.
    private List<(TrackViewModel Vm, string AbsPath)> PrepareTracksForScan()
    {
        var trackPaths = new List<(TrackViewModel Vm, string AbsPath)>();
        var sortedTracks = _host.Tracks
            .OrderBy(vm => vm.Track.DiscNumber)
            .ThenBy(vm => vm.Track.Index);

        foreach (var vm in sortedTracks)
        {
            vm.FingerprintStatus = TrackFingerprintStatus.None;
            vm.FingerprintTooltip = string.Empty;
            vm.FingerprintRecording = null;
            vm.ChosenRelease = null;
            vm.IsFingerprintScanning = false;

            if (_mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
            {
                vm.FingerprintStatus = TrackFingerprintStatus.Failed;
                vm.FingerprintTooltip = "Track's media pool was not found";
                continue;
            }

            vm.IsFingerprintScanning = true;
            vm.IsScanRunning = true;
            trackPaths.Add((vm, _mediaPoolService.Resolve(vm.Track.MediaPoolId, vm.Track.FilePath)));
        }

        return trackPaths;
    }

    // Runs the identification scan, updating each track's badge and the progress readout on the UI
    // thread as results arrive, and returns the raw results keyed by absolute path.
    private async Task<ConcurrentDictionary<string, FileScanResult>> ScanTracksAsync(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, TrackViewModel> pathToVm,
        CancellationToken ct)
    {
        var results = new ConcurrentDictionary<string, FileScanResult>();

        await _trackIdentificationService.IdentifyTracksAsync(
            trackPaths.Select(x => x.AbsPath).ToList(),
            null,
            true,
            result =>
            {
                results[result.FilePath] = result;
                _dispatcher.Post(() =>
                {
                    if (!pathToVm.TryGetValue(result.FilePath, out var vm))
                    {
                        return;
                    }

                    vm.IsFingerprintScanning = false;
                    vm.FingerprintRecording = result.Recording;
                    vm.FingerprintStatus = result.Status switch
                    {
                        FileScanStatus.Matched => TrackFingerprintStatus.Matched,
                        FileScanStatus.LowConfidence => TrackFingerprintStatus.LowConfidence,
                        FileScanStatus.NoMatch => TrackFingerprintStatus.NoMatch,
                        _ => TrackFingerprintStatus.Failed
                    };
                    vm.FingerprintTooltip = _fingerprintCoordinator.BuildTooltip(result);
                    CurrentTrackName = $"Currently scanning: {vm.Track.Name}";
                    Progress++;
                }, DispatcherPriority.Normal);
            },
            ct);

        return results;
    }

    // Ranks release candidates from the matched recordings and, when there are any, asks the user to
    // pick the winning release (seeded with the current album fields). Returns null when nothing matched.
    private async Task<Models.ReleaseCandidate?> PickWinnerAsync(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, FileScanResult> results)
    {
        var recordings = trackPaths
            .Select(tp => results.TryGetValue(tp.AbsPath, out var r) ? r.Recording : null)
            .Where(r => r is not null)
            .Select(r => r!)
            .ToList();

        var topReleases = _fingerprintCoordinator.FindCandidates(recordings, trackPaths.Count);
        if (topReleases.Count == 0)
        {
            return null;
        }

        return await AlbumPickerDialog.ShowAsync(
            topReleases,
            _editSession.EditCollectionName,
            _editSession.EditCollectionArtist,
            _editSession.EditCollectionYear);
    }
}
