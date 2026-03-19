// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;
using Audora.Core.Models;
using Audora.UI;
using Avalonia.Threading;
using Material.Icons;
using ReactiveUI;
using Ripper.Plugin.Services;

namespace Ripper.Plugin.MainView;

public enum RipperState
{
    NoDisc,
    Loading,
    DiscLoaded,
    Ripping
}

public class RipperPluginViewModel : MediaPluginViewModel
{
    private const string DefaultDevice = "/dev/cdrom";
    private readonly IDiscService _discService;
    private string _discArtist = string.Empty;
    private string _discTitle = string.Empty;
    private string _discYearText = string.Empty;
    private string _outputDirectory;

    private CancellationTokenSource? _ripCts;

    private RipperState _state = RipperState.NoDisc;
    private string _statusMessage = string.Empty;

    public RipperPluginViewModel(IDiscService discService)
    {
        _discService = discService;
        _outputDirectory = Path.Combine(Path.GetTempPath(), "AudoraRip");

        LoadDiscCommand = ReactiveCommand.CreateFromTask(LoadDiscAsync);
        RipSelectedCommand = ReactiveCommand.CreateFromTask(RipSelectedTracksAsync);
        SelectAllCommand = ReactiveCommand.Create(() => SetAllIncluded(true));
        SelectNoneCommand = ReactiveCommand.Create(() => SetAllIncluded(false));
        CancelRipCommand = ReactiveCommand.Create(CancelRip);
    }

    // ─── MediaPluginViewModel ─────────────────────────────────────────────────

    public override MaterialIconKind Icon => MaterialIconKind.Disc;
    public override string PluginName => "Ripper";
    public override string FriendlyName => "CD Ripper";

    // ─── State ────────────────────────────────────────────────────────────────

    public RipperState State
    {
        get => _state;
        private set
        {
            this.RaiseAndSetIfChanged(ref _state, value);
            this.RaisePropertyChanged(nameof(IsNoDisc));
            this.RaisePropertyChanged(nameof(IsLoading));
            this.RaisePropertyChanged(nameof(IsDiscReady));
            this.RaisePropertyChanged(nameof(IsRipping));
            this.RaisePropertyChanged(nameof(IsNotRipping));
        }
    }

    public bool IsNoDisc => _state == RipperState.NoDisc;
    public bool IsLoading => _state == RipperState.Loading;
    public bool IsDiscReady => _state is RipperState.DiscLoaded or RipperState.Ripping;
    public bool IsRipping => _state == RipperState.Ripping;
    public bool IsNotRipping => _state != RipperState.Ripping;

    // ─── Disc metadata ────────────────────────────────────────────────────────

    public string DiscTitle
    {
        get => _discTitle;
        set => this.RaiseAndSetIfChanged(ref _discTitle, value);
    }

    public string DiscArtist
    {
        get => _discArtist;
        set => this.RaiseAndSetIfChanged(ref _discArtist, value);
    }

    /// <summary>Year as an editable string (empty when unknown).</summary>
    public string DiscYearText
    {
        get => _discYearText;
        set => this.RaiseAndSetIfChanged(ref _discYearText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public string OutputDirectory
    {
        get => _outputDirectory;
        set => this.RaiseAndSetIfChanged(ref _outputDirectory, value);
    }

    // ─── Track list ───────────────────────────────────────────────────────────

    public ObservableCollection<DiscTrackViewModel> Tracks { get; } = [];

    // ─── Commands ─────────────────────────────────────────────────────────────

    public ICommand LoadDiscCommand { get; }
    public ICommand RipSelectedCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand CancelRipCommand { get; }

    public override TrackCollection GetItem(Guid id)
    {
        throw new NotSupportedException();
    }

    public override void PerformSearch(string terms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task LoadDiscAsync()
    {
        State = RipperState.Loading;
        StatusMessage = string.Empty;
        Tracks.Clear();

        try
        {
            var disc = await _discService.LoadDiscAsync(DefaultDevice);

            if (disc is null)
            {
                StatusMessage = "No audio disc detected — check the drive and try again.";
                State = RipperState.NoDisc;
                return;
            }

            DiscTitle = disc.Title;
            DiscArtist = disc.Artist;
            DiscYearText = disc.Year > 0 ? disc.Year.ToString() : string.Empty;

            foreach (var track in disc.Tracks)
            {
                Tracks.Add(new DiscTrackViewModel(track));
            }

            StatusMessage = disc.MetadataError ?? string.Empty;
            State = RipperState.DiscLoaded;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to read disc: {ex.Message}";
            State = RipperState.NoDisc;
        }
    }

    private async Task RipSelectedTracksAsync()
    {
        var selected = Tracks.Where(t => t.IsIncluded).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        // Build output folder: <TempPath>/AudoraRip/<Safe disc title>
        var safeDisc = MakeSafeFilename(string.IsNullOrWhiteSpace(DiscTitle) ? "UnknownDisc" : DiscTitle);
        var outputDir = Path.Combine(OutputDirectory, safeDisc);
        Directory.CreateDirectory(outputDir);

        _ripCts = new CancellationTokenSource();

        SetTrackEditability(false);
        State = RipperState.Ripping;

        var ripped = 0;
        var cancelled = false;

        foreach (var trackVm in selected)
        {
            if (_ripCts.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            trackVm.IsRipping = true;
            trackVm.IsComplete = false;
            trackVm.HasError = false;
            trackVm.Progress = 0;

            var filename = $"{trackVm.Number:D2} - {MakeSafeFilename(trackVm.Title)}.wav";
            var outputPath = Path.Combine(outputDir, filename);

            StatusMessage = $"Ripping track {trackVm.Number}: {trackVm.Title}…";

            var reporter = new Progress<double>(pct =>
                Dispatcher.UIThread.Post(() => trackVm.Progress = pct * 100));

            try
            {
                await _discService.RipTrackAsync(
                    trackVm.Track, DefaultDevice, outputPath, reporter, _ripCts.Token);

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    trackVm.IsRipping = false;
                    trackVm.IsComplete = true;
                    trackVm.Progress = 100;
                });

                ripped++;
            }
            catch (OperationCanceledException)
            {
                await Dispatcher.UIThread.InvokeAsync(() => trackVm.IsRipping = false);
                cancelled = true;
                break;
            }
            catch (Exception ex)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    trackVm.IsRipping = false;
                    trackVm.HasError = true;
                });
                StatusMessage = $"Error on track {trackVm.Number}: {ex.Message}";
            }
        }

        _ripCts.Dispose();
        _ripCts = null;

        SetTrackEditability(true);
        State = RipperState.DiscLoaded;

        if (!cancelled)
        {
            StatusMessage = ripped == 0
                ? "No tracks ripped."
                : $"Done — {ripped} track{(ripped != 1 ? "s" : "")} saved to {outputDir}";
        }
        else
        {
            StatusMessage = ripped == 0
                ? "Rip cancelled."
                : $"Cancelled — {ripped} track{(ripped != 1 ? "s" : "")} saved to {outputDir}";
        }
    }

    private void CancelRip()
    {
        _ripCts?.Cancel();
        StatusMessage = "Cancelling…";
    }

    private void SetAllIncluded(bool value)
    {
        foreach (var t in Tracks)
        {
            t.IsIncluded = value;
        }
    }

    private void SetTrackEditability(bool editable)
    {
        foreach (var t in Tracks)
        {
            t.IsEditable = editable;
        }
    }

    private static string MakeSafeFilename(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c)).Trim();
    }
}