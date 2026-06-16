// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.TrackSplitter.Services;
using Aurena.Core;
using Aurena.UI;
using Aurena.UI.Threading;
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

internal class TrackSplitterViewModel : ReactiveObject, IActivatableViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IEncodingProfileService _encodingProfileService;
    private readonly SilenceDetectionService _silenceDetection;
    private readonly TrackExtractionService _trackExtraction;

    private CancellationTokenSource? _cts;
    private SplitterState _state = SplitterState.Idle;

    public TrackSplitterViewModel(
        SilenceDetectionService silenceDetection,
        TrackExtractionService trackExtraction,
        TrackPreviewService previewService,
        IEncodingProfileService encodingProfileService,
        IDispatcher dispatcher)
    {
        _silenceDetection = silenceDetection;
        _trackExtraction = trackExtraction;
        _encodingProfileService = encodingProfileService;
        _dispatcher = dispatcher;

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

        OpenFileCommand = ReactiveCommand.CreateFromObservable(() =>
            OpenFileInteraction.Handle(Unit.Default)
                .Do(path =>
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        LoadFile(path);
                    }
                }));

        SelectOutputFolderCommand = ReactiveCommand.CreateFromObservable(() =>
            SelectOutputFolderInteraction.Handle(OutputFolder)
                .Do(path =>
                {
                    if (!string.IsNullOrEmpty(path))
                    {
                        OutputFolder = path;
                    }
                }));

        this.WhenActivated(disposables =>
        {
            Observable
                .StartAsync(LoadProfilesAsync)
                .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Track splitter profile load failed"))
                .DisposeWith(disposables);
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

    public ViewModelActivator Activator { get; } = new();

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
        _cts = new CancellationTokenSource();
        State = SplitterState.Analysing;
        StatusMessage = "Detecting silence breaks…";
        Progress = 0;
        Segments.SplitPoints.Clear();

        var reporter = new Progress<double>(pct =>
            _dispatcher.Post(() =>
            {
                Progress = pct * 100;
                StatusMessage = $"Detecting silence breaks… {pct:P0}";
            }));

        try
        {
            var (splitPoints, actualDuration, peaks) = await _silenceDetection.DetectSplitPointsAsync(
                FilePath,
                SilenceThresholdDb,
                TimeSpan.FromMilliseconds(MinimumSilenceMs),
                TimeSpan.FromMilliseconds(MinTrackDurationMs),
                PreConvertToWav,
                reporter,
                _cts.Token);

            await _dispatcher.InvokeAsync(() =>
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
        catch (OperationCanceledException)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                StatusMessage = "Analysis cancelled.";
                State = SplitterState.Idle;
            });
        }
        catch (Exception ex)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                StatusMessage = $"Analysis failed: {ex.Message}";
                State = SplitterState.Idle;
            });
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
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

        _cts = new CancellationTokenSource();
        State = SplitterState.Extracting;
        StatusMessage = "Extracting tracks…";
        Progress = 0;

        var reporter = new Progress<double>(pct =>
            _dispatcher.Post(() =>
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

            var outputPaths = await _trackExtraction.ExtractTracksAsync(
                FilePath,
                outputDir,
                segments,
                SelectedProfile,
                reporter,
                _cts.Token);

            var sourceDir = Path.GetFullPath(Path.GetDirectoryName(FilePath) ?? string.Empty);
            var isCustomDir = !string.Equals(
                Path.GetFullPath(outputDir), sourceDir,
                StringComparison.OrdinalIgnoreCase);

            await _dispatcher.InvokeAsync(() =>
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
            await _dispatcher.InvokeAsync(() =>
            {
                StatusMessage = "Extraction cancelled.";
                State = SplitterState.Review;
            });
        }
        catch (Exception ex)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                StatusMessage = $"Extraction failed: {ex.Message}";
                State = SplitterState.Review;
            });
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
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

    private async Task LoadProfilesAsync()
    {
        var profiles = await _encodingProfileService.GetAllAsync();
        foreach (var p in profiles)
        {
            AvailableProfiles.Add(p);
        }

        SelectedProfile = AvailableProfiles.FirstOrDefault();
    }
}
