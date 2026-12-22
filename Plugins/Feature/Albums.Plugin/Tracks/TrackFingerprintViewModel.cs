// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Collections.Concurrent;
using System.Windows.Input;
using Albums.Plugin.MediaScan;
using Aurena.Core;
using Aurena.Core.Extensions;
using Aurena.UI;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// The fingerprint-scan workflow of the metadata editor, split out of AlbumMetadataEditorViewModel: owns
// the scan's cancellation token and progress readout, drives MusicBrainz identification across the
// album's tracks, and writes the resolved outcome back through the shared TrackEditSession. Touches the
// rest of the editor only through that session (whose IsLocked it raises while a scan runs, so every
// mutating edit command is disabled) and the host's track list.
internal sealed class TrackFingerprintViewModel : ViewModelBase
{
    private readonly TrackEditSession _editSession;
    private readonly IEditorDialogs _dialogs;
    private readonly ITrackFingerprintCoordinator _fingerprintCoordinator;
    private readonly IAlbumEditorHost _host;
    private readonly ILogger<TrackFingerprintViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly ITrackIdentifier _trackIdentifier;
    private CancellationTokenSource? _cts;

    public TrackFingerprintViewModel(
        IAlbumEditorHost host,
        TrackEditSession editSession,
        IDispatcher dispatcher,
        IMediaPoolService mediaPoolService,
        ITrackFingerprintCoordinator fingerprintCoordinator,
        ITrackIdentifier trackIdentifier,
        IEditorDialogs dialogs,
        ILogger<TrackFingerprintViewModel> logger)
        : base(dispatcher)
    {
        _host = host;
        _editSession = editSession;
        _mediaPoolService = mediaPoolService;
        _fingerprintCoordinator = fingerprintCoordinator;
        _trackIdentifier = trackIdentifier;
        _dialogs = dialogs;
        _logger = logger;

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

            // Build inputs from the results dictionary, populated synchronously, not from the rows, which the
            // dispatcher updates later.
            var inputs = BuildScanInputs(trackPaths, results);
            var outcome = await _fingerprintCoordinator.ResolveOutcomeAsync(winner, inputs, ct);
            ApplyOutcome(outcome, pathToVm);
        }
        catch (OperationCanceledException)
        {
            // Cancelled — leave partial results visible.
        }
        catch (Exception ex)
        {
            // RunCommand is an ICommand, so nothing can subscribe to its ThrownExceptions; whatever escapes
            // here goes to ReactiveUI's default handler and takes the UI scheduler with it.
            _logger.LogUiOperationFailed("fingerprint the album's tracks", ex);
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
                vm.Fingerprint.EndScan();
            }
        }
    }

    // The coordinator's inputs from the scan results: only tracks that matched a recording, in scan order so
    // disc/track resolution stays stable.
    private static List<FingerprintTrackInput> BuildScanInputs(
        IReadOnlyList<(TrackViewModel Vm, string AbsPath)> trackPaths,
        IReadOnlyDictionary<string, FileScanResult> results)
    {
        return trackPaths
            .Where(tp => results.TryGetValue(tp.AbsPath, out var r) && r.Recording is not null)
            .Select(tp => new FingerprintTrackInput(
                tp.AbsPath, results[tp.AbsPath].Recording!, tp.Vm.Edit.Index, tp.Vm.Track.DiscNumber))
            .ToList();
    }

    // Applies a resolved outcome to the edit session (the album fields, only when a release was chosen) and to
    // the matched track rows, keyed back by absolute path.
    private void ApplyOutcome(FingerprintOutcome outcome, IReadOnlyDictionary<string, TrackViewModel> pathToVm)
    {
        if (outcome.CollectionName is not null)
        {
            _editSession.EditCollectionName = outcome.CollectionName;
        }

        if (outcome.CollectionArtist is not null)
        {
            _editSession.EditCollectionArtist = outcome.CollectionArtist;
        }

        if (outcome.CollectionYear is not null)
        {
            _editSession.EditCollectionYear = outcome.CollectionYear;
        }

        if (outcome.AlbumSidecar is not null)
        {
            _editSession.ProposedAlbumSidecar = outcome.AlbumSidecar;
        }

        foreach (var trackOutcome in outcome.Tracks)
        {
            if (!pathToVm.TryGetValue(trackOutcome.Key, out var vm))
            {
                continue;
            }

            vm.Edit.Name = trackOutcome.Name;
            vm.ProposedSidecar = trackOutcome.ProposedSidecar;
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
            vm.Fingerprint.Clear();

            if (_mediaPoolService.GetById(vm.Track.MediaPoolId) is null)
            {
                vm.Fingerprint.Show(TrackFingerprintStatus.Failed, "Track's media pool was not found");
                continue;
            }

            vm.Fingerprint.BeginScan();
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

        await _trackIdentifier.IdentifyTracksAsync(
            trackPaths.Select(x => x.AbsPath).ToList(),
            null,
            true,
            result =>
            {
                results[result.FilePath] = result;
                OnUi(() =>
                {
                    if (!pathToVm.TryGetValue(result.FilePath, out var vm))
                    {
                        return;
                    }

                    vm.Fingerprint.Identified(
                        result.Status switch
                        {
                            FileScanStatus.Matched => TrackFingerprintStatus.Matched,
                            FileScanStatus.LowConfidence => TrackFingerprintStatus.LowConfidence,
                            FileScanStatus.NoMatch => TrackFingerprintStatus.NoMatch,
                            _ => TrackFingerprintStatus.Failed
                        },
                        _fingerprintCoordinator.BuildTooltip(result));
                    CurrentTrackName = $"Currently scanning: {vm.Track.Name}";
                    Progress++;
                }, DispatcherPriority.Normal);
            },
            ct);

        return results;
    }

    // Ranks release candidates from the matched recordings and, when there are any, asks the user to
    // pick the winning release (seeded with the current album fields). Returns null when nothing matched.
    private async Task<ReleaseCandidate?> PickWinnerAsync(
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

        return await _dialogs.PickReleaseAsync(
            topReleases,
            _editSession.EditCollectionName,
            _editSession.EditCollectionArtist,
            _editSession.EditCollectionYear);
    }
}