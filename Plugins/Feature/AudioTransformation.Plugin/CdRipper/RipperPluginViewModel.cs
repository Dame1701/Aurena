// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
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
    internal const string MetadataLookupFailedMessage =
        "The album details could not be found online. Type them in before ripping.";

    private readonly IDiscService _discService;
    private readonly IEncodingProfileService _encodingProfileService;
    private readonly ObservableAsPropertyHelper<bool> _isDiscReady;
    private readonly ObservableAsPropertyHelper<bool> _isLoading;

    private readonly ObservableAsPropertyHelper<bool> _isNoDisc;
    private readonly ObservableAsPropertyHelper<bool> _isNotRipping;
    private readonly ObservableAsPropertyHelper<bool> _isRipping;
    private readonly ILogger<RipperPluginViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ICdRipSubmissionService _ripSubmissionService;
    private readonly CdRipperSettings _settings;
    private readonly SerialDisposable _trackSubscriptions = new();
    private readonly IWorkflowEngine _workflowEngine;

    private bool? _allTracksSelected;
    private DiscTrackViewModel? _currentlyPlayingTrack;

    // Carried from the loaded disc into the submitted workflow; the grid edits titles, not the release id.
    private string _mbReleaseId = string.Empty;
    private IReadOnlyList<DiscTrackViewModel>? _ripTracks;

    // The in-flight rip this tab submitted, and the rows it is producing (in submit order). Null when no rip
    // of ours is running — a workflow someone else submitted is the Workflows tab's business, not this tab's.
    private WorkflowId? _ripWorkflowId;

    public RipperPluginViewModel(
        IDiscService discService,
        ICdRipSubmissionService ripSubmissionService,
        IWorkflowEngine workflowEngine,
        IEncodingProfileService encodingProfileService,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        CdRipperSettings settings,
        IDispatcher dispatcher,
        ILogger<RipperPluginViewModel> logger)
        : base(dispatcher, messageBus)
    {
        _discService = discService;
        _ripSubmissionService = ripSubmissionService;
        _workflowEngine = workflowEngine;
        _messageBus = messageBus;
        _encodingProfileService = encodingProfileService;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _logger = logger;

        AvailableProfiles = [];
        AvailablePools = [];

        LoadDiscCommand = ReactiveCommand.CreateFromTask(LoadDiscAsync);
        // A rip needs somewhere to put the audio and a format to write it in, and both are null only when none
        // are configured at all. Gating the button on them says so up front — the two combos above it are
        // visibly empty — rather than letting the user press rip and get an error back.
        RipSelectedCommand = ReactiveCommand.CreateFromTask(RipSelectedTracksAsync,
            this.WhenAnyValue(
                x => x.HasSelectedTracks, x => x.SelectedPool, x => x.SelectedProfile,
                (hasTracks, pool, profile) => hasTracks && pool is not null && profile is not null));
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
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = RipperState.NoDisc;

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

    /// <summary>
    ///     Whether the disc is still carrying the placeholders it gets when the MusicBrainz lookup fails —
    ///     "Unknown Album" by "Unknown Artist", tracks named after their number. Ripping in that state produces a
    ///     folder nobody can identify later, so the rip is confirmed first.
    ///     <para>
    ///         Read from the editable fields rather than the lookup's outcome, so typing a name in by hand after a
    ///         failed lookup clears the warning — which is exactly what the user should do.
    ///     </para>
    /// </summary>
    public bool HasPlaceholderMetadata =>
        string.IsNullOrWhiteSpace(DiscTitle) || DiscTitle == Disc.UnknownTitle ||
        string.IsNullOrWhiteSpace(DiscArtist) || DiscArtist == Disc.UnknownArtist;

    /// <summary>
    ///     Set by the view to a modal confirmation. Null means no view is wired up (design time, tests), in which
    ///     case the rip proceeds — a missing dialog must not be able to block ripping altogether.
    /// </summary>
    public Func<Task<bool>>? ConfirmUnnamedRip { get; set; }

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
    public ICommand CancelRipCommand { get; }
    public ICommand RipSelectedCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand RefreshMetadataCommand { get; }
    public ICommand EjectCommand { get; }

    // Once only: the bus subscriptions below live for the VM's lifetime (they are not disposed with the
    // activation), so wiring them here — rather than in the per-activation InitialiseAsync — avoids adding a
    // duplicate set on every tab switch. The reloads thereafter run off those subscriptions.
    protected override async Task InitialiseOnceAsync()
    {
        await ReloadProfilesAsync(_encodingProfileService);
        await ReloadPoolsAsync(_mediaPoolService);

        // Delivery marshalled onto the UI thread for us — the handler writes bound track rows, and bus
        // handlers otherwise arrive off-thread (docs/ui-threading.md).
        SubscribeOnUi<WorkflowStatusChangedEvent>(OnRipWorkflowStatus);

        _messageBus.SubscribeAsync<EncodingProfilesChangedEvent>(async _ =>
            await ReloadProfilesAsync(_encodingProfileService));
        _messageBus.SubscribeAsync<MediaPoolsChangedEvent>(async _ =>
            await ReloadPoolsAsync(_mediaPoolService));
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


    protected override void ScanForMedia()
    {
    }

    // ─── Implementation ───────────────────────────────────────────────────────

    private async Task ReloadProfilesAsync(IEncodingProfileService encodingProfileService)
    {
        var profiles = await encodingProfileService.GetAllAsync();
        var currentId = SelectedProfile?.Id;

        await RunOnUi(() =>
        {
            AvailableProfiles.ReplaceWith(profiles);

            SelectedProfile = (currentId.HasValue
                ? AvailableProfiles.FirstOrDefault(p => p.Id == currentId.Value)
                : null) ?? AvailableProfiles.FirstOrDefault();
        });
    }

    private async Task ReloadPoolsAsync(IMediaPoolService mediaPoolService)
    {
        var pools = await mediaPoolService.GetAllAsync();
        var currentId = SelectedPool?.Id;

        await RunOnUi(() =>
        {
            AvailablePools.ReplaceWith(pools);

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

            _mbReleaseId = disc.MusicBrainzReleaseId;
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
            StatusMessage = disc.MetadataLookupFailed ? MetadataLookupFailedMessage : string.Empty;
            State = RipperState.DiscLoaded;
        }
        catch (Exception ex)
        {
            StatusMessage = $"The disc could not be read. {FriendlyError.Describe(ex)}";
            _logger.LogError(ex, "Reading the disc in {Device} failed", _settings.Device);
            State = RipperState.NoDisc;
        }
    }

    private async Task RipSelectedTracksAsync()
    {
        // The command's canExecute already covers all three; this is the compiler's null proof, and a backstop
        // for anything invoking the command directly. There is no message to show because there is no way to
        // get here from the UI — the button is disabled instead.
        var selected = Tracks.Where(t => t.IsIncluded).ToList();
        if (selected.Count == 0 || SelectedPool is null || SelectedProfile is null)
        {
            return;
        }

        var ext = _encodingProfileService.FileExtensionFor(SelectedProfile);

        // Confirm before ripping an album nobody will be able to identify afterwards. Asked here, at submit,
        // rather than failing the workflow later: once the rip is running the audio is the expensive part and
        // faulting would roll it back, whereas names can still be fixed by editing the album. Ask before any
        // state changes — the user may be about to go and correct the title instead.
        if (HasPlaceholderMetadata && ConfirmUnnamedRip is not null && !await ConfirmUnnamedRip())
        {
            return;
        }

        // The drive is about to belong to the rip workflow; a preview stream would fight it for the device.
        await StopCurrentPreviewAsync();

        // Titles are edited in this grid, so the disc model has to carry the user's edits into the workflow.
        foreach (var trackVm in selected)
        {
            trackVm.Track.Title = trackVm.Title;
            trackVm.Track.AlbumArtist = DiscArtist;
        }

        var disc = new Disc
        {
            Title = DiscTitle,
            Artist = DiscArtist,
            Year = int.TryParse(DiscYearText, out var year) ? year : 0,
            MusicBrainzReleaseId = _mbReleaseId
        };

        foreach (var trackVm in selected)
        {
            trackVm.IsComplete = false;
            trackVm.HasError = false;
            trackVm.Progress = 0;
        }

        try
        {
            // Remember which rows this workflow is producing, in submit order: the engine reports progress as
            // "item k of n" within a node, and the nodes process in exactly this order, so k indexes back here.
            _ripTracks = selected;
            _ripWorkflowId = await _ripSubmissionService.SubmitRipAsync(
                disc, [.. selected.Select(t => t.Track)], SelectedPool, SelectedProfile, ext, _settings.Device);

            // Show each row's bar from the moment it is queued, so the tab visibly has something in flight
            // before the first progress tick arrives. Only after a successful submit — a rip that failed to
            // queue must not leave rows looking busy.
            foreach (var trackVm in selected)
            {
                trackVm.IsRipping = true;
            }

            SetTrackEditability(false);
            State = RipperState.Ripping;
            StatusMessage = $"Queued — {selected.Count} track{(selected.Count != 1 ? "s" : "")}…";
        }
        catch (Exception ex)
        {
            _ripTracks = null;
            _ripWorkflowId = null;
            StatusMessage = $"The rip could not be started. {FriendlyError.Describe(ex)}";
            _logger.LogError(ex, "Queueing the rip failed");
        }
    }

    // ─── Rip progress, fed by the workflow engine ─────────────────────────────

    /// <summary>
    ///     Projects the engine's advisory progress back onto the track rows, so the tab shows what it always
    ///     showed — a per-track bar — while the actual work runs in the engine. Only this tab's own in-flight
    ///     rip is tracked; every other workflow belongs to the Workflows tab.
    ///     <para>
    ///         Two nodes produce a track's file, so each owns half its bar: <c>cd-rip</c> fills 0–50%, then
    ///         <c>encode</c> fills 50–100% — the same split the old inline loop used, now derived from the
    ///         engine rather than hand-scaled at the call site.
    ///     </para>
    /// </summary>
    private void OnRipWorkflowStatus(WorkflowStatusChangedEvent e)
    {
        var status = e.Status;
        if (_ripWorkflowId is not { } id || status.Id != id || _ripTracks is not { } tracks)
        {
            return;
        }

        if (status.Status is WorkflowStatus.Completed or WorkflowStatus.Faulted or WorkflowStatus.Cancelled)
        {
            CompleteRip(status, tracks);
            return;
        }

        var stage = status.CurrentNodeIndex >= 0 && status.CurrentNodeIndex < status.NodeNames.Length
            ? status.NodeNames[status.CurrentNodeIndex]
            : string.Empty;

        var half = stage switch
        {
            _ when stage == CdRipNode.LogicalName => 0,
            _ when stage == EncodeNode.LogicalName => 1,
            _ => -1 // claiming the album or writing tags — no per-track bar to move
        };

        StatusMessage = status.Message ?? StatusMessage;
        if (half < 0 || status.TotalItems <= 0)
        {
            return;
        }

        // The node reports (itemIndex + itemFraction) / total, so the in-flight item's own fraction is
        // whatever is left once the completed whole items are subtracted.
        var completed = Math.Clamp(status.CompletedItems, 0, tracks.Count);
        var inFlightFraction = Math.Clamp(
            status.CurrentNodeFraction * status.TotalItems - completed, 0d, 1d);

        for (var i = 0; i < tracks.Count; i++)
        {
            var trackProgress = i < completed
                ? 50d * (half + 1)
                : i == completed
                    ? 50d * half + 50d * inFlightFraction
                    : 50d * half;

            // Never walk a bar backwards: encode revisits tracks the rip already filled to 50%.
            tracks[i].Progress = Math.Max(tracks[i].Progress, trackProgress);
        }
    }

    private void CompleteRip(WorkflowStatusSnapshot status, IReadOnlyList<DiscTrackViewModel> tracks)
    {
        var succeeded = status.Status == WorkflowStatus.Completed;
        foreach (var trackVm in tracks)
        {
            trackVm.Progress = succeeded ? 100 : trackVm.Progress;
            trackVm.IsRipping = false;
            trackVm.IsComplete = succeeded;
            trackVm.HasError = status.Status == WorkflowStatus.Faulted;
            trackVm.ErrorMessage = status.Status == WorkflowStatus.Faulted
                ? status.Message ?? "Rip failed"
                : string.Empty;
        }

        _ripWorkflowId = null;
        _ripTracks = null;
        SetTrackEditability(true);
        State = RipperState.DiscLoaded;

        StatusMessage = status.Status switch
        {
            WorkflowStatus.Completed => $"Done — {tracks.Count} track{(tracks.Count != 1 ? "s" : "")} ripped.",
            WorkflowStatus.Cancelled => "Rip cancelled.",
            _ => $"Rip failed: {status.Message ?? "see the Workflows tab"}"
        };
    }

    private void CancelRip()
    {
        if (_ripWorkflowId is not { } id)
        {
            return;
        }

        StatusMessage = "Cancelling…";
        FireAndForget.Run(() => _workflowEngine.CancelAsync(id), _logger);
    }

    private void SetTrackEditability(bool editable)
    {
        foreach (var t in Tracks)
        {
            t.IsEditable = editable;
        }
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

    private void SetAllIncluded(bool value)
    {
        foreach (var t in Tracks)
        {
            t.IsIncluded = value;
        }
    }
}