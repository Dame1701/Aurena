// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.TrackSplitter.Services;
using Audora.Core;
using Audora.UI;
using Audora.UI.Threading;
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
    private readonly IObservable<bool> _canPlaySegment;
    private readonly IEncodingProfileService _encodingProfileService;
    private readonly TrackPreviewService _previewService;
    private readonly SilenceDetectionService _silenceDetection;
    private readonly TrackExtractionService _trackExtraction;
    private readonly IDispatcher _dispatcher;
    private List<TrackSegmentViewModel> _allSegments = [];

    private CancellationTokenSource? _cts;
    private const int NoTrackPlaying = -1;

    private string _filePath = string.Empty;
    private TimeSpan? _pendingSeekOffset; // position to start from on next play (nothing-playing case)
    private int _pendingSeekTrackNumber = NoTrackPlaying;

    // ─── Playback ─────────────────────────────────────────────────────────────
    private int _playingTrackNumber = NoTrackPlaying;
    private TrackSegmentViewModel? _selectedSegment;
    private int _selectedSplitHandleIndex = -1;
    private SplitterState _state = SplitterState.Idle;
    private bool _syncingSelection;
    private TimeSpan _viewEnd;
    private TimeSpan _viewStart;
    private List<TrackSegmentViewModel> _visibleTrackSegments = [];

    public TrackSplitterViewModel(
        SilenceDetectionService silenceDetection,
        TrackExtractionService trackExtraction,
        TrackPreviewService previewService,
        IEncodingProfileService encodingProfileService,
        IDispatcher dispatcher)
    {
        _silenceDetection = silenceDetection;
        _trackExtraction = trackExtraction;
        _previewService = previewService;
        _encodingProfileService = encodingProfileService;
        _dispatcher = dispatcher;

        AvailableProfiles = [];
        SplitPoints = [];
        SplitPoints.CollectionChanged += OnSplitPointsChanged;

        AnalyseCommand = ReactiveCommand.CreateFromTask(
            AnalyseAsync,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Idle or SplitterState.Review));

        ExtractCommand = ReactiveCommand.CreateFromTask(
            ExtractAsync,
            this.WhenAnyValue(x => x.State, s => s == SplitterState.Review));

        CancelCommand = ReactiveCommand.Create(
            Cancel,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Analysing or SplitterState.Extracting));

        RegionSelectedCommand = ReactiveCommand.Create<TimeSpan>(SelectRegionAt);
        SeekToPositionCommand = ReactiveCommand.Create<TimeSpan>(SeekToPosition);

        _canPlaySegment = this.WhenAnyValue(x => x.State, s => s == SplitterState.Review);

        PlaySegmentCommand = ReactiveCommand.Create<TrackSegmentViewModel>(
            TogglePlaySegment, _canPlaySegment);

        StopSegmentCommand = ReactiveCommand.Create(
            StopPlayback,
            this.WhenAnyValue(x => x.PlaybackPosition, p => p.HasValue));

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
        get => _filePath;
        private set
        {
            this.RaiseAndSetIfChanged(ref _filePath, value);
            this.RaisePropertyChanged(nameof(HasFile));
            this.RaisePropertyChanged(nameof(NoFile));
        }
    }

    public bool HasFile => !string.IsNullOrEmpty(_filePath);
    public bool NoFile => string.IsNullOrEmpty(_filePath);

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

    public TimeSpan Duration
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RebuildAllSegments();
        }
    }

    // ─── View range (pushed from TrackTimelineControl via OneWayToSource) ─────

    public TimeSpan ViewStart
    {
        get => _viewStart;
        set => this.RaiseAndSetIfChanged(ref _viewStart, value);
    }

    public TimeSpan ViewEnd
    {
        get => _viewEnd;
        set
        {
            this.RaiseAndSetIfChanged(ref _viewEnd, value);
            RefreshVisibleSegments();
        }
    }

    public List<TrackSegmentViewModel> VisibleTrackSegments
    {
        get => _visibleTrackSegments;
        protected set => this.RaiseAndSetIfChanged(ref _visibleTrackSegments, value);
    }

    public TimeSpan HighlightStart => _selectedSegment?.Start ?? TimeSpan.Zero;
    public TimeSpan HighlightEnd => _selectedSegment?.End ?? TimeSpan.Zero;

    /// <summary>Bound two-way to <c>TrackTimelineControl.SelectedSplitIndex</c>.</summary>
    public int SelectedSplitHandleIndex
    {
        get => _selectedSplitHandleIndex;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedSplitHandleIndex, value);
            if (_syncingSelection)
            {
                return;
            }

            _syncingSelection = true;
            try
            {
                var trackNumber = RawHandleIndexToSortedTrackNumber(value);
                _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == trackNumber);
                this.RaisePropertyChanged(nameof(SelectedSegment));
                this.RaisePropertyChanged(nameof(HighlightStart));
                this.RaisePropertyChanged(nameof(HighlightEnd));
            }
            finally
            {
                _syncingSelection = false;
            }
        }
    }

    /// <summary>Bound two-way to <c>ListBox.SelectedItem</c>.</summary>
    public TrackSegmentViewModel? SelectedSegment
    {
        get => _selectedSegment;
        set
        {
            // Guard first — during a refresh the ListBox nulls SelectedItem when ItemsSource
            // changes; we don't want that to overwrite the selection we are about to restore.
            if (_syncingSelection)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedSegment, value);
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
            _syncingSelection = true;
            try
            {
                _selectedSplitHandleIndex = SortedTrackNumberToRawHandleIndex(value?.TrackNumber ?? -1);
                this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            }
            finally
            {
                _syncingSelection = false;
            }
        }
    }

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

    // ─── Split points ─────────────────────────────────────────────────────────

    public ObservableCollection<TimeSpan> SplitPoints { get; }

    // ─── Playback ─────────────────────────────────────────────────────────────

    /// <summary>
    ///     Current playback position, or <c>null</c> when nothing is playing.
    ///     Bound to <see cref="Controls.TrackTimelineControl.PlaybackPosition" />.
    /// </summary>
    public TimeSpan? PlaybackPosition
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ─── Commands ─────────────────────────────────────────────────────────────

    public ICommand AnalyseCommand { get; }
    public ICommand ExtractCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand RegionSelectedCommand { get; }
    public ICommand SeekToPositionCommand { get; }
    public ICommand PlaySegmentCommand { get; }
    public ICommand StopSegmentCommand { get; }
    public ICommand OpenFileCommand { get; }
    public ICommand SelectOutputFolderCommand { get; }

    // ─── Interactions (view registers handlers in WhenActivated) ──────────────

    public Interaction<Unit, string?> OpenFileInteraction { get; }
    public Interaction<string, string?> SelectOutputFolderInteraction { get; }

    public ViewModelActivator Activator { get; } = new();

    // ─── Public entry point ───────────────────────────────────────────────────

    public void LoadFile(string filePath)
    {
        // Dispose old segment commands before clearing; each PlayCommand holds a subscription
        // to _canPlaySegment that would otherwise accumulate across analyses.
        DisposeSegmentCommands(_allSegments);
        _allSegments = [];

        FilePath = filePath;
        Title = Path.GetFileName(filePath);
        OutputFolder = Path.GetDirectoryName(filePath) ?? string.Empty;
        SplitPoints.Clear();
        WaveformSamples = [];
        StatusMessage = string.Empty;
        Progress = 0;
        State = SplitterState.Idle;

        try
        {
            using var tagFile = File.Create(filePath);
            Duration = tagFile.Properties.Duration;
        }
        catch
        {
            Duration = TimeSpan.Zero;
        }

        Observable.StartAsync(AnalyseAsync).Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Track analysis failed"));
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task AnalyseAsync()
    {
        if (string.IsNullOrEmpty(FilePath))
        {
            StatusMessage = "No file loaded.";
            return;
        }

        StopPlayback();
        _cts = new CancellationTokenSource();
        State = SplitterState.Analysing;
        StatusMessage = "Detecting silence breaks…";
        Progress = 0;
        SplitPoints.Clear();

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
                    Duration = actualDuration;
                }

                if (peaks.Length > 0)
                {
                    WaveformSamples = peaks;
                }

                foreach (var pt in splitPoints)
                {
                    SplitPoints.Add(pt);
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
            var segments = _allSegments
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

    public void ClearFile()
    {
        _cts?.Cancel();
        StopPlayback();
        FilePath = string.Empty;
        Title = string.Empty;
        OutputFolder = string.Empty;
        Duration = TimeSpan.Zero;
        SplitPoints.Clear();
        WaveformSamples = [];
        StatusMessage = string.Empty;
        Progress = 0;
        State = SplitterState.Idle;
    }

    private void SelectRegionAt(TimeSpan clickedTime)
    {
        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        var trackNumber = TrackSlotAt(clickedTime);

        _syncingSelection = true;
        try
        {
            _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == trackNumber);
            _selectedSplitHandleIndex = SortedTrackNumberToRawHandleIndex(trackNumber);
            this.RaisePropertyChanged(nameof(SelectedSegment));
            this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private int TrackSlotAt(TimeSpan clickedTime)
    {
        var ordered = SplitPoints.OrderBy(t => t).ToList();
        var boundaries = new List<TimeSpan>(ordered.Count + 2) { TimeSpan.Zero };
        boundaries.AddRange(ordered);
        boundaries.Add(Duration);

        var boundariesAtOrBeforeClick = boundaries.TakeWhile(b => b <= clickedTime).Count();
        var lastTrackSlot = boundaries.Count - 1; // clamp a click exactly at Duration into the final track
        return Math.Min(boundariesAtOrBeforeClick, lastTrackSlot);
    }

    private void OnSplitPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Keep _selectedSplitHandleIndex valid when splits are removed.
        // Add/Replace don't change raw indices of existing entries.
        if (e.Action == NotifyCollectionChangedAction.Remove)
        {
            var removed = e.OldStartingIndex;
            if (removed == _selectedSplitHandleIndex)
            {
                _selectedSplitHandleIndex = -1;
                _selectedSegment = null;
            }
            else if (removed < _selectedSplitHandleIndex)
            {
                _selectedSplitHandleIndex--;
            }
        }
        else if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            _selectedSplitHandleIndex = -1;
            _selectedSegment = null;
        }

        RebuildAllSegments();
    }

    // ─── Segment building ────────────────────────────────────────────────────

    /// <summary>
    ///     Rebuilds <see cref="_allSegments" /> from the current split points.
    ///     Preserves any names the user has already edited (matched by track number).
    ///     Called whenever the split-point list or duration changes structurally.
    /// </summary>
    private void RebuildAllSegments()
    {
        if (Duration <= TimeSpan.Zero)
        {
            DisposeSegmentCommands(_allSegments);
            _allSegments = [];
            RefreshVisibleSegments();
            return;
        }

        var editedTrackNames = _allSegments.ToDictionary(s => s.TrackNumber, s => s.TrackName);
        var baseName = Path.GetFileNameWithoutExtension(_filePath);

        // Strip split points at or within one audio frame (23 ms) of the file boundaries.
        // A handle dragged to Duration creates a (Duration, Duration) pair — a zero-duration
        // segment that exports as a 0-byte file. Same logic for points at Zero.
        var minGap = TimeSpan.FromMilliseconds(23);
        var ordered = SplitPoints
            .Where(t => t >= minGap && t <= Duration - minGap)
            .OrderBy(t => t)
            .ToList();

        var boundaries = new List<TimeSpan>(ordered.Count + 2) { TimeSpan.Zero };
        boundaries.AddRange(ordered);
        boundaries.Add(Duration);

        var prevSegments = _allSegments;
        _allSegments = boundaries
            .Zip(boundaries.Skip(1), (start, end) => (Start: start, End: end))
            .Select((seg, idx) =>
            {
                var trackNumber = idx + 1;
                var defaultName = string.IsNullOrEmpty(baseName)
                    ? $"Track {trackNumber:D2}"
                    : $"{baseName} {trackNumber:D2}";

                var vm = new TrackSegmentViewModel
                {
                    TrackNumber = trackNumber,
                    Start = seg.Start,
                    End = seg.End,
                    TrackName = editedTrackNames.TryGetValue(trackNumber, out var n) ? n : defaultName,
                    IsPlaying = trackNumber == _playingTrackNumber,
                    IsPaused = trackNumber == _pendingSeekTrackNumber && _pendingSeekOffset.HasValue
                };
                vm.PlayCommand = ReactiveCommand.Create(() => TogglePlaySegment(vm), _canPlaySegment);
                vm.StopCommand = StopSegmentCommand;
                return vm;
            })
            .ToList();

        // Dispose old commands after building the new list so the new segments are ready
        // before subscriptions from the old ones are released.
        DisposeSegmentCommands(prevSegments);

        RefreshVisibleSegments();
    }

    /// <summary>
    ///     Filters <see cref="_allSegments" /> to the current view range and updates
    ///     <see cref="VisibleTrackSegments" />.  Reuses existing VM instances so that
    ///     user-edited <see cref="TrackSegmentViewModel.TrackName" /> values survive zoom/pan.
    /// </summary>
    private void RefreshVisibleSegments()
    {
        if (_allSegments.Count == 0)
        {
            _syncingSelection = true;
            try
            {
                VisibleTrackSegments = [];
                _selectedSegment = null;
                _selectedSplitHandleIndex = -1;
                this.RaisePropertyChanged(nameof(SelectedSegment));
                this.RaisePropertyChanged(nameof(HighlightStart));
                this.RaisePropertyChanged(nameof(HighlightEnd));
                this.RaisePropertyChanged(nameof(SelectedSplitHandleIndex));
            }
            finally
            {
                _syncingSelection = false;
            }

            return;
        }

        var viewStart = _viewStart;
        var viewEnd = _viewEnd > TimeSpan.Zero ? _viewEnd : Duration;

        RefreshSegmentFlags();

        _syncingSelection = true;
        try
        {
            // Filter without recreating — preserves TrackName edits across zoom/pan
            VisibleTrackSegments = _allSegments
                .Where(s => s.Start < viewEnd && s.End > viewStart)
                .ToList();

            // Restore selection
            if (_selectedSplitHandleIndex >= 0 && _selectedSplitHandleIndex < SplitPoints.Count)
            {
                var handleTime = SplitPoints[_selectedSplitHandleIndex];
                _selectedSegment = _visibleTrackSegments.FirstOrDefault(s => s.Start == handleTime);
            }
            else
            {
                var prevTrack = _selectedSegment?.TrackNumber ?? -1;
                _selectedSegment = prevTrack > 0
                    ? _visibleTrackSegments.FirstOrDefault(s => s.TrackNumber == prevTrack)
                    : null;
            }

            this.RaisePropertyChanged(nameof(SelectedSegment));
            this.RaisePropertyChanged(nameof(HighlightStart));
            this.RaisePropertyChanged(nameof(HighlightEnd));
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private static void DisposeSegmentCommands(List<TrackSegmentViewModel> segments)
    {
        foreach (var seg in segments)
        {
            (seg.PlayCommand as IDisposable)?.Dispose();
        }
    }

    // ─── Selection index helpers ──────────────────────────────────────────────

    /// <summary>
    ///     Returns the 1-based sorted track number whose start split is at raw collection
    ///     index <paramref name="rawIndex" />.  Track 1 has no start split → -1.
    /// </summary>
    private int RawHandleIndexToSortedTrackNumber(int rawIndex)
    {
        if (rawIndex < 0 || rawIndex >= SplitPoints.Count)
        {
            return -1;
        }

        var splitTime = SplitPoints[rawIndex];
        var sortedRank = SplitPoints.Count(t => t < splitTime); // 0-based rank in sorted order
        return sortedRank + 2;
    }

    /// <summary>
    ///     Returns the raw collection index of the split that starts
    ///     <paramref name="trackNumber" /> (sorted track numbers, 1-based).
    /// </summary>
    private int SortedTrackNumberToRawHandleIndex(int trackNumber)
    {
        if (trackNumber < 2 || SplitPoints.Count == 0)
        {
            return -1;
        }

        var sortedIdx = trackNumber - 2;
        var sorted = SplitPoints.OrderBy(t => t).ToList();
        if (sortedIdx >= sorted.Count)
        {
            return -1;
        }

        return SplitPoints.IndexOf(sorted[sortedIdx]);
    }

    // ─── Playback helpers ─────────────────────────────────────────────────────

    private void SeekToPosition(TimeSpan clickedTime)
    {
        if (State != SplitterState.Review || Duration <= TimeSpan.Zero)
        {
            return;
        }

        var segment = _allSegments.FirstOrDefault(s => clickedTime >= s.Start && clickedTime < s.End)
                      ?? _allSegments.LastOrDefault();
        if (segment is null)
        {
            return;
        }

        var clickedSegmentIsPlaying = _playingTrackNumber == segment.TrackNumber;
        var anotherSegmentIsPlaying = _playingTrackNumber != NoTrackPlaying;

        if (clickedSegmentIsPlaying)
        {
            PlaybackPosition = clickedTime;
            _previewService.SeekTo(clickedTime, segment.End);
        }
        else if (anotherSegmentIsPlaying)
        {
            PlaySegmentFrom(segment, clickedTime);
        }
        else
        {
            // Pressing play later starts from here rather than the segment start.
            PlaybackPosition = clickedTime;
            _pendingSeekOffset = clickedTime;
            _pendingSeekTrackNumber = segment.TrackNumber;
        }
    }

    private void TogglePlaySegment(TrackSegmentViewModel segment)
    {
        var clickedSegmentIsPlaying = _playingTrackNumber == segment.TrackNumber;
        if (clickedSegmentIsPlaying)
        {
            PausePlayback();
            return;
        }

        var hasPendingSeekForSegment = _pendingSeekTrackNumber == segment.TrackNumber && _pendingSeekOffset.HasValue;
        var startFrom = hasPendingSeekForSegment
            ? _pendingSeekOffset.Value
            : segment.Start;

        PlaySegmentFrom(segment, startFrom);
    }

    private void PlaySegmentFrom(TrackSegmentViewModel segment, TimeSpan startFrom)
    {
        ClearPendingSeek();
        _playingTrackNumber = segment.TrackNumber;
        PlaybackPosition = startFrom;
        RefreshSegmentFlags();

        _previewService.PlaySegment(
            FilePath, startFrom, segment.End,
            pos => _dispatcher.Post(() =>
            {
                if (_playingTrackNumber == segment.TrackNumber)
                {
                    PlaybackPosition = pos;
                }
            }, DispatcherPriority.Background),
            () => _dispatcher.Post(() =>
            {
                if (_playingTrackNumber == segment.TrackNumber)
                {
                    StopPlayback();
                }
            }));
    }

    private void PausePlayback()
    {
        var pausedAt = PlaybackPosition;
        _previewService.Stop();
        // Keep PlaybackPosition where it is — don't reset it
        if (pausedAt.HasValue)
        {
            _pendingSeekOffset = pausedAt;
            _pendingSeekTrackNumber = _playingTrackNumber;
        }

        _playingTrackNumber = NoTrackPlaying;
        RefreshSegmentFlags();
    }

    private void StopPlayback()
    {
        _previewService.Stop();
        _playingTrackNumber = NoTrackPlaying;
        PlaybackPosition = null;
        ClearPendingSeek();
        RefreshSegmentFlags();
    }

    private void ClearPendingSeek()
    {
        _pendingSeekOffset = null;
        _pendingSeekTrackNumber = NoTrackPlaying;
    }

    private void RefreshSegmentFlags()
    {
        var playingTrackNumber = _playingTrackNumber;
        var pausedTrackNumber = _pendingSeekTrackNumber;
        var hasPendingSeek = _pendingSeekOffset.HasValue;

        foreach (var seg in _allSegments)
        {
            seg.IsPlaying = seg.TrackNumber == playingTrackNumber;
            seg.IsPaused = !seg.IsPlaying && seg.TrackNumber == pausedTrackNumber && hasPendingSeek;
        }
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