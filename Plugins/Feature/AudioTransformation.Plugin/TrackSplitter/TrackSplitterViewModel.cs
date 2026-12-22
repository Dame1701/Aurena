// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Extensions;
using Aurena.UI.Common;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;
using File = TagLib.File;

namespace AudioTransformation.Plugin.TrackSplitter;

internal enum SplitterState
{
    Idle,
    Analysing,
    Review,
    Extracting,
    Done
}

/// <summary>The silence-detection step, as a delegate so tests can drive its timing.</summary>
internal delegate Task<(List<TimeSpan> SplitPoints, TimeSpan ActualDuration, float[] WaveformPeaks)> SplitPointDetector(
    string filePath,
    double thresholdDb,
    TimeSpan minimumSilenceDuration,
    TimeSpan minimumTrackDuration,
    bool preConvertToWav,
    IProgress<double>? progress,
    CancellationToken cancellationToken);

/// <summary>Cuts the reviewed segments out of the file and encodes each one to the chosen profile.</summary>
internal delegate Task<List<string>> TrackExtractor(
    string sourceFile,
    string outputDir,
    List<TrackExtractionService.SegmentInfo> segments,
    EncodingProfileItem profile,
    IProgress<double>? progress,
    CancellationToken cancellationToken);

internal class TrackSplitterViewModel : ViewModelBase
{
    private readonly IEncodingProfileService _encodingProfileService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly SplitPointDetector _detectSplitPoints;
    private bool _profilesInitialised;
    private readonly TrackExtractor _extractTracks;

    private CancellationTokenSource? _cts;
    private SplitterState _state = SplitterState.Idle;

    public TrackSplitterViewModel(
        SilenceDetectionService silenceDetection,
        TrackExtractionService trackExtraction,
        TrackPreviewService previewService,
        IEncodingProfileService encodingProfileService,
        IDispatcher dispatcher,
        IMemoryMessageBus messageBus)
        : this(silenceDetection.DetectSplitPointsAsync, trackExtraction.ExtractTracksAsync, previewService,
            encodingProfileService, dispatcher, messageBus)
    {
    }

    internal TrackSplitterViewModel(
        SplitPointDetector detectSplitPoints,
        TrackExtractor extractTracks,
        ISegmentPreview previewService,
        IEncodingProfileService encodingProfileService,
        IDispatcher dispatcher,
        IMemoryMessageBus messageBus)
        : base(dispatcher)
    {
        _detectSplitPoints = detectSplitPoints;
        _messageBus = messageBus;
        _extractTracks = extractTracks;
        _encodingProfileService = encodingProfileService;

        Playback = new SegmentPlaybackController(previewService, dispatcher);
        var canPlaySegment = this.WhenAnyValue(x => x.State, s => s == SplitterState.Review);
        Segments = new TrackSegmentCollection(Playback, canPlaySegment);

        AvailableProfiles = [];

        AnalyseCommand = ReactiveCommand.CreateFromTask(
            AnalyseAsync,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Idle or SplitterState.Review));

        ExtractCommand = ReactiveCommand.CreateFromTask(
            ExtractAsync,
            this.WhenAnyValue(x => x.State, s => s == SplitterState.Review));

        CancelCommand = ReactiveCommand.Create(
            Cancel,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Analysing or SplitterState.Extracting));

        RegionSelectedCommand = ReactiveCommand.Create<TimeSpan>(Segments.SelectRegionAt);
        SeekToPositionCommand = ReactiveCommand.Create<TimeSpan>(SeekToPosition);

        OpenFileInteraction = new Interaction<Unit, string?>();
        SelectOutputFolderInteraction = new Interaction<string, string?>();

        // A picker's answer arrives on whatever thread finished the interaction (not the UI thread on macOS),
        // and what it changes is bound to the timeline, so it is applied through the dispatcher.
        OpenFileCommand = ReactiveCommand.CreateFromObservable(() =>
            OpenFileInteraction.Handle(Unit.Default)
                .Do(path =>
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        OnUi(() => LoadFile(path));
                    }
                }));

        SelectOutputFolderCommand = ReactiveCommand.CreateFromObservable(() =>
            SelectOutputFolderInteraction.Handle(OutputFolder)
                .Do(path =>
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        OnUi(() => OutputFolder = path);
                    }
                }));

        this.WhenActivated((CompositeDisposable _) =>
        {
            // Once only: the bus subscription lives for the VM's lifetime, so repeating it per activation would
            // stack duplicate reloads.
            if (_profilesInitialised)
            {
                return;
            }

            _profilesInitialised = true;

            Disposables.Add(_messageBus.SubscribeAsync<EncodingProfilesChangedEvent>(async _ =>
                await ReloadProfilesAsync()));

            Observable
                .StartAsync(ReloadProfilesAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Track splitter profile load failed"));
        });
    }

    /// <summary>The segment/region model — bound by the timeline and the track list.</summary>
    public TrackSegmentCollection Segments { get; }

    /// <summary>The segment-preview transport — owns playback position and play/pause state.</summary>
    public SegmentPlaybackController Playback { get; }

    // ─── State ────────────────────────────────────────────────────────────────

    public SplitterState State
    {
        get => _state;
        private set
        {
            this.RaiseAndSetIfChanged(ref _state, value);
            this.RaisePropertyChanged(nameof(IsIdle));
            this.RaisePropertyChanged(nameof(IsAnalysing));
            this.RaisePropertyChanged(nameof(IsReview));
            this.RaisePropertyChanged(nameof(IsExtracting));
            this.RaisePropertyChanged(nameof(IsDone));
            this.RaisePropertyChanged(nameof(IsBusy));
        }
    }

    public bool IsIdle => _state == SplitterState.Idle;
    public bool IsAnalysing => _state == SplitterState.Analysing;
    public bool IsReview => _state == SplitterState.Review;
    public bool IsExtracting => _state == SplitterState.Extracting;
    public bool IsDone => _state == SplitterState.Done;
    public bool IsBusy => _state is SplitterState.Analysing or SplitterState.Extracting;

    // ─── File / metadata ──────────────────────────────────────────────────────

    public string FilePath
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasFile));
            this.RaisePropertyChanged(nameof(NoFile));
            Segments.FilePath = value;
            Playback.SetSource(value);
        }
    } = string.Empty;

    public bool HasFile => !string.IsNullOrEmpty(FilePath);
    public bool NoFile => string.IsNullOrEmpty(FilePath);

    /// <summary>
    ///     Directory where extracted tracks will be written.
    ///     Defaults to the source file's directory; user can override via the folder picker.
    ///     Resets to the source directory whenever a new file is loaded.
    /// </summary>
    public string OutputFolder
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public float[] WaveformSamples
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];


    public string Title
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // ─── Settings ─────────────────────────────────────────────────────────────

    public double SilenceThresholdDb
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = -60.0;

    public int MinimumSilenceMs
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 1000;

    public int MinTrackDurationMs
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 4000;

    public bool PreConvertToWav
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<EncodingProfileItem> AvailableProfiles { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ─── Progress / status ────────────────────────────────────────────────────

    public double Progress
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string StatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // ─── Commands ─────────────────────────────────────────────────────────────

    public ICommand AnalyseCommand { get; }
    public ICommand ExtractCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand RegionSelectedCommand { get; }
    public ICommand SeekToPositionCommand { get; }
    public ICommand OpenFileCommand { get; }
    public ICommand SelectOutputFolderCommand { get; }

    // ─── Interactions (view registers handlers in WhenActivated) ──────────────

    public Interaction<Unit, string?> OpenFileInteraction { get; }
    public Interaction<string, string?> SelectOutputFolderInteraction { get; }

    // ─── Public entry point ───────────────────────────────────────────────────

    public void LoadFile(string filePath)
    {
        Segments.Clear();

        FilePath = filePath;
        Title = Path.GetFileName(filePath);
        OutputFolder = Path.GetDirectoryName(filePath) ?? string.Empty;
        WaveformSamples = [];
        StatusMessage = string.Empty;
        Progress = 0;
        State = SplitterState.Idle;

        try
        {
            using var tagFile = File.Create(filePath);
            Segments.Duration = tagFile.Properties.Duration;
        }
        catch
        {
            Segments.Duration = TimeSpan.Zero;
        }

        Observable.StartAsync(AnalyseAsync).Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Track analysis failed"));
    }

    public void ClearFile()
    {
        _cts?.Cancel();
        Playback.Stop();
        FilePath = string.Empty;
        Title = string.Empty;
        OutputFolder = string.Empty;
        Segments.Clear();
        WaveformSamples = [];
        StatusMessage = string.Empty;
        Progress = 0;
        State = SplitterState.Idle;
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task AnalyseAsync()
    {
        if (string.IsNullOrEmpty(FilePath))
        {
            StatusMessage = "No file loaded.";
            return;
        }

        Playback.Stop();
        var cts = BeginRun();
        State = SplitterState.Analysing;
        StatusMessage = "Detecting silence breaks…";
        Progress = 0;
        Segments.SplitPoints.Clear();

        var reporter = new Progress<double>(pct =>
            OnUi(() =>
            {
                Progress = pct * 100;
                StatusMessage = $"Detecting silence breaks… {pct:P0}";
            }));

        try
        {
            var (splitPoints, actualDuration, peaks) = await _detectSplitPoints(
                FilePath,
                SilenceThresholdDb,
                TimeSpan.FromMilliseconds(MinimumSilenceMs),
                TimeSpan.FromMilliseconds(MinTrackDurationMs),
                PreConvertToWav,
                reporter,
                cts.Token);

            if (!ReferenceEquals(_cts, cts))
            {
                return; // superseded by a newer analysis; its result is stale
            }

            await RunOnUi(() =>
            {
                if (actualDuration > TimeSpan.Zero)
                {
                    Segments.Duration = actualDuration;
                }

                if (peaks.Length > 0)
                {
                    WaveformSamples = peaks;
                }

                foreach (var pt in splitPoints)
                {
                    Segments.SplitPoints.Add(pt);
                }

                StatusMessage = splitPoints.Count == 0
                    ? "No silence regions found — adjust threshold and try again."
                    : $"Found {splitPoints.Count} split point{(splitPoints.Count != 1 ? "s" : "")}. Review and extract.";

                Progress = 100;
                State = SplitterState.Review;
            });
        }
        catch (OperationCanceledException) when (!ReferenceEquals(_cts, cts))
        {
            // Superseded by a newer analysis, which owns the state now.
        }
        catch (OperationCanceledException)
        {
            await RunOnUi(() =>
            {
                StatusMessage = "Analysis cancelled.";
                State = SplitterState.Idle;
            });
        }
        catch (Exception ex) when (ReferenceEquals(_cts, cts))
        {
            await RunOnUi(() =>
            {
                StatusMessage = $"The analysis did not finish. {FriendlyError.Describe(ex)}";
                State = SplitterState.Idle;
            });
        }
        finally
        {
            EndRun(cts);
        }
    }

    // A new run cancels the one it replaces; each run then disposes only its own source.
    private CancellationTokenSource BeginRun()
    {
        _cts?.Cancel();
        return _cts = new CancellationTokenSource();
    }

    private void EndRun(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_cts, cts))
        {
            _cts = null;
        }

        cts.Dispose();
    }

    private async Task ExtractAsync()
    {
        if (string.IsNullOrEmpty(FilePath) || SelectedProfile is null)
        {
            StatusMessage = "Select an encoding profile before extracting.";
            return;
        }

        var outputDir = string.IsNullOrEmpty(OutputFolder)
            ? Path.GetDirectoryName(FilePath) ?? Path.GetTempPath()
            : OutputFolder;

        var cts = BeginRun();
        State = SplitterState.Extracting;
        StatusMessage = "Extracting tracks…";
        Progress = 0;

        var reporter = new Progress<double>(pct =>
            OnUi(() =>
            {
                Progress = pct * 100;
                StatusMessage = $"Extracting tracks… {pct:P0}";
            }));

        try
        {
            var segments = Segments.AllSegments
                .Where(s => s.End > s.Start) // guard against any zero-duration segment
                .Select(s => new TrackExtractionService.SegmentInfo(s.Start, s.End, s.TrackName))
                .ToList();

            var outputPaths = await _extractTracks(
                FilePath,
                outputDir,
                segments,
                SelectedProfile,
                reporter,
                cts.Token);

            var sourceDir = Path.GetFullPath(Path.GetDirectoryName(FilePath) ?? string.Empty);
            var isCustomDir = !string.Equals(
                Path.GetFullPath(outputDir), sourceDir,
                StringComparison.OrdinalIgnoreCase);

            await RunOnUi(() =>
            {
                StatusMessage =
                    $"Done — {outputPaths.Count} track{(outputPaths.Count != 1 ? "s" : "")} written to {outputDir}";
                Progress = 100;
                State = SplitterState.Review;
            });

            if (isCustomDir)
            {
                FileUtilities.OpenFolder(outputDir);
            }
        }
        catch (OperationCanceledException)
        {
            await RunOnUi(() =>
            {
                StatusMessage = "Extraction cancelled.";
                State = SplitterState.Review;
            });
        }
        catch (Exception ex)
        {
            await RunOnUi(() =>
            {
                StatusMessage = $"The tracks were not extracted. {FriendlyError.Describe(ex)}";
                State = SplitterState.Review;
            });
        }
        finally
        {
            EndRun(cts);
        }
    }

    private void Cancel()
    {
        _cts?.Cancel();
        StatusMessage = "Cancelling…";
    }

    private void SeekToPosition(TimeSpan clickedTime)
    {
        if (State != SplitterState.Review)
        {
            return;
        }

        Playback.Seek(clickedTime);
    }

    private async Task ReloadProfilesAsync()
    {
        var profiles = await _encodingProfileService.GetAllAsync();
        var currentId = SelectedProfile?.Id;

        await RunOnUi(() =>
        {
            AvailableProfiles.ReplaceWith(profiles);

            SelectedProfile = (currentId.HasValue
                ? AvailableProfiles.FirstOrDefault(p => p.Id == currentId.Value)
                : null) ?? AvailableProfiles.FirstOrDefault();
        });
    }
}
