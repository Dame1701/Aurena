// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.CdRipper.Settings;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;

namespace AudioTransformation.Plugin.CdRipper;

internal enum RipperState
{
    NoDisc,
    Loading,
    DiscLoaded,
    Ripping
}

internal class RipperPluginViewModel : MediaPluginViewModel
{
    private readonly IDiscService _discService;
    private readonly IDispatcher _dispatcher;
    private readonly IEncodingProfileService _encodingProfileService;
    private readonly IReadOnlyList<IEncodingFormatDescriptor> _formatDescriptors;
    private readonly ObservableAsPropertyHelper<bool> _isDiscReady;
    private readonly ObservableAsPropertyHelper<bool> _isLoading;

    private readonly ObservableAsPropertyHelper<bool> _isNoDisc;
    private readonly ObservableAsPropertyHelper<bool> _isNotRipping;
    private readonly ObservableAsPropertyHelper<bool> _isRipping;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly CdRipperSettings _settings;
    private readonly SerialDisposable _trackSubscriptions = new();

    private bool? _allTracksSelected;
    private DiscTrackViewModel? _currentlyPlayingTrack;

    private CancellationTokenSource? _ripCts;

    private RipperState _state = RipperState.NoDisc;

    public RipperPluginViewModel(
        IDiscService discService,
        IEncodingProfileService encodingProfileService,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        CdRipperSettings settings,
        IEnumerable<IEncodingFormatDescriptor> formatDescriptors,
        IDispatcher dispatcher)
    {
        _discService = discService;
        _messageBus = messageBus;
        _encodingProfileService = encodingProfileService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _formatDescriptors = formatDescriptors.ToList();
        _dispatcher = dispatcher;

        AvailableProfiles = [];
        AvailablePools = [];

        LoadDiscCommand = ReactiveCommand.CreateFromTask(LoadDiscAsync);
        RipSelectedCommand = ReactiveCommand.CreateFromTask(RipSelectedTracksAsync,
            this.WhenAnyValue(x => x.HasSelectedTracks));
        SelectAllCommand = ReactiveCommand.Create(() => SetAllIncluded(true));
        SelectNoneCommand = ReactiveCommand.Create(() => SetAllIncluded(false));
        CancelRipCommand = ReactiveCommand.Create(CancelRip);
        RefreshMetadataCommand = ReactiveCommand.CreateFromTask(LoadDiscAsync);
        EjectCommand = ReactiveCommand.CreateFromTask(EjectDiscAsync);

        _isNoDisc = this.WhenAnyValue(x => x.State)
            .Select(s => s == RipperState.NoDisc)
            .ToProperty(this, x => x.IsNoDisc);

        _isLoading = this.WhenAnyValue(x => x.State)
            .Select(s => s == RipperState.Loading)
            .ToProperty(this, x => x.IsLoading);

        _isDiscReady = this.WhenAnyValue(x => x.State)
            .Select(s => s is RipperState.DiscLoaded or RipperState.Ripping)
            .ToProperty(this, x => x.IsDiscReady);

        _isRipping = this.WhenAnyValue(x => x.State)
            .Select(s => s == RipperState.Ripping)
            .ToProperty(this, x => x.IsRipping);

        _isNotRipping = this.WhenAnyValue(x => x.State)
            .Select(s => s != RipperState.Ripping)
            .ToProperty(this, x => x.IsNotRipping);
    }

    // ─── MediaPluginViewModel ─────────────────────────────────────────────────

    public override IconDescriptor Icon => GeometryIcons.CdRip;
    public override string PluginName => "Ripper";
    public override string FriendlyName => "CD Ripper";

    // ─── State ────────────────────────────────────────────────────────────────

    public RipperState State
    {
        get => _state;
        private set => this.RaiseAndSetIfChanged(ref _state, value);
    }

    public bool IsNoDisc => _isNoDisc.Value;
    public bool IsLoading => _isLoading.Value;
    public bool IsDiscReady => _isDiscReady.Value;
    public bool IsRipping => _isRipping.Value;
    public bool IsNotRipping => _isNotRipping.Value;

    public bool HasSelectedTracks
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // ─── Disc metadata ────────────────────────────────────────────────────────

    public string DiscTitle
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string DiscArtist
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    /// <summary>Year as an editable string (empty when unknown).</summary>
    public string DiscYearText
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string StatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // ─── Pool + profile selectors ─────────────────────────────────────────────

    public ObservableCollection<MediaPool> AvailablePools { get; }

    public MediaPool? SelectedPool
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

    // ─── Track list ───────────────────────────────────────────────────────────

    public ObservableCollection<DiscTrackViewModel> Tracks { get; } = [];

    /// <summary>
    ///     Tri-state binding for the "select all" checkbox.
    ///     true = all included, false = none included, null = mixed.
    ///     Setting true/false calls SetAllIncluded; the indeterminate state is
    ///     display-only and cannot be set by the user.
    /// </summary>
    public bool? AllTracksSelected
    {
        get => _allTracksSelected;
        set
        {
            if (value is true)
            {
                SetAllIncluded(true);
            }

            if (value is false)
            {
                SetAllIncluded(false);
            }
            // null (indeterminate) is computed, not user-settable
        }
    }

    // ─── Commands ─────────────────────────────────────────────────────────────

    public ICommand LoadDiscCommand { get; }
    public ICommand RipSelectedCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand CancelRipCommand { get; }
    public ICommand RefreshMetadataCommand { get; }
    public ICommand EjectCommand { get; }

    protected override async Task InitialiseAsync()
    {
        await ReloadProfilesAsync(_encodingProfileService);
        await ReloadPoolsAsync(_mediaPoolService);

        _messageBus.SubscribeAsync<EncodingProfilesChangedEvent>(async _ =>
            await ReloadProfilesAsync(_encodingProfileService)).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(async _ =>
            await ReloadPoolsAsync(_mediaPoolService)).BindToApplicationLifetime();
    }

    private void UpdateAllTracksSelected()
    {
        if (Tracks.Count == 0)
        {
            HasSelectedTracks = false;
            return;
        }

        HasSelectedTracks = Tracks.Any(t => t.IsIncluded);

        var allOn = Tracks.All(t => t.IsIncluded);
        var allOff = Tracks.All(t => !t.IsIncluded);
        var next = allOn ? true : allOff ? (bool?)false : null;
        if (_allTracksSelected == next)
        {
            return;
        }

        _allTracksSelected = next;
        this.RaisePropertyChanged(nameof(AllTracksSelected));
    }


    public override void PerformSearch(string terms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task ReloadProfilesAsync(IEncodingProfileService encodingProfileService)
    {
        var profiles = await encodingProfileService.GetAllAsync();
        var currentId = SelectedProfile?.Id;

        await _dispatcher.InvokeAsync(() =>
        {
            AvailableProfiles.Clear();
            foreach (var p in profiles)
            {
                AvailableProfiles.Add(p);
            }

            SelectedProfile = (currentId.HasValue
                ? AvailableProfiles.FirstOrDefault(p => p.Id == currentId.Value)
                : null) ?? AvailableProfiles.FirstOrDefault();
        });
    }

    private async Task ReloadPoolsAsync(IMediaPoolService mediaPoolService)
    {
        var pools = await mediaPoolService.GetAllAsync();
        var currentId = SelectedPool?.Id;

        await _dispatcher.InvokeAsync(() =>
        {
            AvailablePools.Clear();
            foreach (var p in pools)
            {
                AvailablePools.Add(p);
            }

            SelectedPool = (currentId.HasValue
                               ? AvailablePools.FirstOrDefault(p => p.Id == currentId.Value)
                               : null)
                           ?? AvailablePools.FirstOrDefault(p => p.IsDefault)
                           ?? AvailablePools.FirstOrDefault();
        });
    }

    private async Task LoadDiscAsync()
    {
        State = RipperState.Loading;
        StatusMessage = string.Empty;
        Tracks.Clear();

        try
        {
            var disc = await _discService.LoadDiscAsync(_settings.Device);

            if (disc is null)
            {
                StatusMessage = "No audio disc detected — check the drive and try again.";
                State = RipperState.NoDisc;
                return;
            }

            DiscTitle = disc.Title;
            DiscArtist = disc.Artist;
            DiscYearText = disc.Year > 0 ? disc.Year.ToString() : string.Empty;

            var trackDisposables = new CompositeDisposable();
            foreach (var track in disc.Tracks)
            {
                var vm = new DiscTrackViewModel(track, ToggleTrackPreviewAsync);
                vm.WhenAnyValue(x => x.IsIncluded)
                    .Subscribe(_ => UpdateAllTracksSelected())
                    .DisposeWith(trackDisposables);
                Tracks.Add(vm);
            }

            _trackSubscriptions.Disposable = trackDisposables;

            UpdateAllTracksSelected();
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

        if (SelectedPool is null)
        {
            StatusMessage = "No media pool selected — configure one in the Media Pools editor.";
            return;
        }

        if (SelectedProfile is null)
        {
            StatusMessage = "No encoding profile selected — create one in the Encoding Profiles editor.";
            return;
        }

        var safeArtist =
            FileUtilities.SanitizeFileName(string.IsNullOrWhiteSpace(DiscArtist) ? "Unknown Artist" : DiscArtist);
        var safeTitle =
            FileUtilities.SanitizeFileName(string.IsNullOrWhiteSpace(DiscTitle) ? "Unknown Album" : DiscTitle);
        var outputDir = Path.Combine(SelectedPool.RootPath, safeArtist, safeTitle);
        Directory.CreateDirectory(outputDir);

        var ext = _formatDescriptors.FirstOrDefault(d => d.Format == SelectedProfile.Format)?.FileExtension
                  ?? SelectedProfile.Format.ToString().ToLowerInvariant();

        await StopCurrentPreviewAsync();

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
            trackVm.Track.AlbumArtist = DiscArtist;

            var filename = FileUtilities.FormatTrackFileName(trackVm.Number, trackVm.Title, ext);
            var outputPath = Path.Combine(outputDir, filename);

            StatusMessage = $"Ripping track {trackVm.Number}: {trackVm.Title}…";

            var reporter = new Progress<double>(pct =>
                _dispatcher.Post(() => trackVm.Progress = pct * 100));

            try
            {
                await _discService.RipTrackAsync(
                    trackVm.Track, _settings.Device, outputPath, SelectedProfile, reporter, _ripCts.Token);

                await _dispatcher.InvokeAsync(() =>
                {
                    trackVm.IsRipping = false;
                    trackVm.IsComplete = true;
                    trackVm.IsIncluded = false;
                    trackVm.Progress = 100;
                });

                ripped++;
            }
            catch (OperationCanceledException)
            {
                await _dispatcher.InvokeAsync(() => trackVm.IsRipping = false);
                cancelled = true;
                break;
            }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    trackVm.IsRipping = false;
                    trackVm.HasError = true;
                    trackVm.ErrorMessage = ex.Message;
                });
                StatusMessage = $"Error on track {trackVm.Number}: {ex.Message}";
            }
        }

        _ripCts.Dispose();
        _ripCts = null;

        SetTrackEditability(true);
        State = RipperState.DiscLoaded;

        if (!cancelled && ripped > 0)
        {
            _messageBus.Publish(new AlbumRipCompletedEvent(outputDir, SelectedPool.Id));
        }

        StatusMessage = cancelled
            ? ripped == 0
                ? "Rip cancelled."
                : $"Cancelled — {ripped} track{(ripped != 1 ? "s" : "")} saved to {outputDir}"
            : ripped == 0
                ? "No tracks ripped."
                : $"Done — {ripped} track{(ripped != 1 ? "s" : "")} saved to {outputDir}";
    }

    private async Task StopCurrentPreviewAsync()
    {
        if (_currentlyPlayingTrack is { } current)
        {
            await _discService.StopPlaybackAsync();
            current.IsPlaying = false;
            _currentlyPlayingTrack = null;
        }
    }

    private async Task ToggleTrackPreviewAsync(DiscTrackViewModel trackVm)
    {
        if (trackVm.IsPlaying)
        {
            await StopCurrentPreviewAsync();
        }
        else
        {
            await StopCurrentPreviewAsync();

            trackVm.IsPlaying = true;
            _currentlyPlayingTrack = trackVm;

            // Playback runs in background; reset state when it ends naturally
            Observable
                .StartAsync(() => _discService.PlayTrackAsync(trackVm.Track, _settings.Device))
                .ObserveOn(AvaloniaScheduler.Instance)
                .Subscribe(
                    _ =>
                    {
                        trackVm.IsPlaying = false;
                        if (_currentlyPlayingTrack == trackVm)
                        {
                            _currentlyPlayingTrack = null;
                        }
                    },
                    ex => Log.Logger.Error(ex, "CD track playback failed"));
        }
    }

    private async Task EjectDiscAsync()
    {
        if (_currentlyPlayingTrack is { } playing)
        {
            await _discService.StopPlaybackAsync();
            playing.IsPlaying = false;
            _currentlyPlayingTrack = null;
        }

        Tracks.Clear();
        DiscTitle = string.Empty;
        DiscArtist = string.Empty;
        DiscYearText = string.Empty;
        StatusMessage = string.Empty;
        State = RipperState.NoDisc;

        await _discService.EjectAsync(_settings.Device);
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
}