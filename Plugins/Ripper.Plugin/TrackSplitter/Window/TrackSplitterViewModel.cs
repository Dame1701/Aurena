// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.UI;
using Avalonia.Threading;
using ReactiveUI;
using Ripper.Plugin.TrackSplitter.Services;
using File = TagLib.File;
using Task = System.Threading.Tasks.Task;

namespace Ripper.Plugin.TrackSplitter.UI;

public enum SplitterState
{
    Idle,
    Analysing,
    Review,
    Extracting,
    Done
}

public class TrackSplitterViewModel : ReactiveObject
{
    private readonly SilenceDetectionService _silenceDetection;
    private readonly TrackExtractionService _trackExtraction;
    private readonly WaveformSamplingService _waveformSampling;

    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _waveformCts;
    private TimeSpan _duration;
    private string _filePath = string.Empty;
    private bool _isLoadingWaveform;
    private int _minimumSilenceMs = 1000;
    private bool _preConvertToWav;
    private double _progress;
    private EncodingProfileItem? _selectedProfile;
    private double _silenceThresholdDb = -60.0;
    private SplitterState _state = SplitterState.Idle;
    private string _statusMessage = string.Empty;
    private string _title = string.Empty;
    private float[] _waveformSamples = [];

    public TrackSplitterViewModel(
        SilenceDetectionService silenceDetection,
        TrackExtractionService trackExtraction,
        WaveformSamplingService waveformSampling,
        IEncodingProfileService encodingProfileService)
    {
        _silenceDetection = silenceDetection;
        _trackExtraction = trackExtraction;
        _waveformSampling = waveformSampling;

        AvailableProfiles = [];
        SplitPoints = [];

        AnalyseCommand = ReactiveCommand.CreateFromTask(
            AnalyseAsync,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Idle or SplitterState.Review));

        ExtractCommand = ReactiveCommand.CreateFromTask(
            ExtractAsync,
            this.WhenAnyValue(x => x.State, s => s == SplitterState.Review));

        CancelCommand = ReactiveCommand.Create(
            Cancel,
            this.WhenAnyValue(x => x.State, s => s is SplitterState.Analysing or SplitterState.Extracting));

        AddSplitPointCommand = ReactiveCommand.Create(
            AddSplitPoint,
            this.WhenAnyValue(x => x.State, s => s == SplitterState.Review));

        LoadProfilesAsync(encodingProfileService);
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

    public float[] WaveformSamples
    {
        get => _waveformSamples;
        private set => this.RaiseAndSetIfChanged(ref _waveformSamples, value);
    }

    public bool IsLoadingWaveform
    {
        get => _isLoadingWaveform;
        private set => this.RaiseAndSetIfChanged(ref _isLoadingWaveform, value);
    }

    public string Title
    {
        get => _title;
        private set => this.RaiseAndSetIfChanged(ref _title, value);
    }

    public TimeSpan Duration
    {
        get => _duration;
        private set => this.RaiseAndSetIfChanged(ref _duration, value);
    }

    // ─── Settings ─────────────────────────────────────────────────────────────

    public double SilenceThresholdDb
    {
        get => _silenceThresholdDb;
        set => this.RaiseAndSetIfChanged(ref _silenceThresholdDb, value);
    }

    public int MinimumSilenceMs
    {
        get => _minimumSilenceMs;
        set => this.RaiseAndSetIfChanged(ref _minimumSilenceMs, value);
    }

    public bool PreConvertToWav
    {
        get => _preConvertToWav;
        set => this.RaiseAndSetIfChanged(ref _preConvertToWav, value);
    }

    public ObservableCollection<EncodingProfileItem> AvailableProfiles { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get => _selectedProfile;
        set => this.RaiseAndSetIfChanged(ref _selectedProfile, value);
    }

    // ─── Progress / status ────────────────────────────────────────────────────

    public double Progress
    {
        get => _progress;
        private set => this.RaiseAndSetIfChanged(ref _progress, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    // ─── Split points ─────────────────────────────────────────────────────────

    public ObservableCollection<TimeSpan> SplitPoints { get; }

    // ─── Commands ─────────────────────────────────────────────────────────────

    public ICommand AnalyseCommand { get; }
    public ICommand ExtractCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand AddSplitPointCommand { get; }

    // ─── Public entry point ───────────────────────────────────────────────────

    public void LoadFile(string filePath)
    {
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = new CancellationTokenSource();

        FilePath = filePath;
        Title = Path.GetFileName(filePath);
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

        _ = LoadWaveformAsync(filePath, _waveformCts.Token);
    }

    private async Task LoadWaveformAsync(string filePath, CancellationToken cancellationToken)
    {
        IsLoadingWaveform = true;
        try
        {
            var samples = await _waveformSampling.SampleAsync(filePath, null, cancellationToken);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                WaveformSamples = samples;
                IsLoadingWaveform = false;
            });
        }
        catch (OperationCanceledException)
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsLoadingWaveform = false);
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                StatusMessage = $"Waveform load failed: {ex.Message}";
                IsLoadingWaveform = false;
            });
        }
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task AnalyseAsync()
    {
        if (string.IsNullOrEmpty(FilePath))
        {
            StatusMessage = "No file loaded.";
            return;
        }

        _cts = new CancellationTokenSource();
        State = SplitterState.Analysing;
        StatusMessage = "Detecting silence…";
        Progress = 0;
        SplitPoints.Clear();

        var reporter = new Progress<double>(pct =>
            Dispatcher.UIThread.Post(() =>
            {
                Progress = pct * 100;
                StatusMessage = $"Detecting silence… {pct:P0}";
            }));

        try
        {
            var (splitPoints, actualDuration) = await _silenceDetection.DetectSplitPointsAsync(
                FilePath,
                SilenceThresholdDb,
                TimeSpan.FromMilliseconds(MinimumSilenceMs),
                PreConvertToWav,
                reporter,
                _cts.Token);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (actualDuration > TimeSpan.Zero)
                    Duration = actualDuration;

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
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                StatusMessage = "Analysis cancelled.";
                State = SplitterState.Idle;
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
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

        _cts = new CancellationTokenSource();
        State = SplitterState.Extracting;
        StatusMessage = "Extracting tracks…";
        Progress = 0;

        var reporter = new Progress<double>(pct =>
            Dispatcher.UIThread.Post(() =>
            {
                Progress = pct * 100;
                StatusMessage = $"Extracting tracks… {pct:P0}";
            }));

        try
        {
            var outputPaths = await _trackExtraction.ExtractTracksAsync(
                FilePath,
                [.. SplitPoints],
                Duration,
                SelectedProfile,
                reporter,
                _cts.Token);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var dir = Path.GetDirectoryName(outputPaths.FirstOrDefault()) ?? string.Empty;
                StatusMessage =
                    $"Done — {outputPaths.Count} track{(outputPaths.Count != 1 ? "s" : "")} written to {dir}";
                Progress = 100;
                State = SplitterState.Done;
            });
        }
        catch (OperationCanceledException)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                StatusMessage = "Extraction cancelled.";
                State = SplitterState.Review;
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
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
        _waveformCts?.Cancel();
        _waveformCts?.Dispose();
        _waveformCts = null;

        FilePath = string.Empty;
        Title = string.Empty;
        Duration = TimeSpan.Zero;
        SplitPoints.Clear();
        WaveformSamples = [];
        IsLoadingWaveform = false;
        StatusMessage = string.Empty;
        Progress = 0;
        State = SplitterState.Idle;
    }

    private void AddSplitPoint()
    {
        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        // Add a new point at the midpoint of the longest gap
        var points = SplitPoints.OrderBy(t => t).ToList();
        var boundaries = new List<TimeSpan> { TimeSpan.Zero };
        boundaries.AddRange(points);
        boundaries.Add(Duration);

        var longestGap = boundaries
            .Zip(boundaries.Skip(1), (a, b) => (Start: a, End: b, Length: b - a))
            .MaxBy(g => g.Length);

        SplitPoints.Add(longestGap.Start + TimeSpan.FromTicks(longestGap.Length.Ticks / 2));
    }

    private async void LoadProfilesAsync(IEncodingProfileService encodingProfileService)
    {
        var profiles = await encodingProfileService.GetAllAsync();
        foreach (var p in profiles)
        {
            AvailableProfiles.Add(p);
        }

        SelectedProfile = AvailableProfiles.FirstOrDefault();
    }
}