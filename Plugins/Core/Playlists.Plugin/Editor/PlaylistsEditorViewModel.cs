// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Net;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows.Input;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;
using Playlists.Plugin.AudioMuse;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Events;
using Playlists.Plugin.Services;
using Playlists.Plugin.Shared;
using Playlists.Plugin.SmartPlaylists;
using ReactiveUI;

namespace Playlists.Plugin.Editor;

public class PlaylistsEditorViewModel : EditorViewModel
{

    // The media tab currently in front, tracked off SelectedPluginChangedEvent. When it's the Playlists
    // tab and this editor is the active panel, changing the selection — or the tab itself becoming active
    // — opens the selected playlist in the tab automatically. A BehaviorSubject so the auto-open pipeline
    // sees the latest tab on subscribe.
    private readonly BehaviorSubject<string?> _activePluginName = new(null);
    private readonly AudioMuseClient _audioMuseClient;

    // Whether the editor panel is expanded, tracked off EditorPanelExpandedChangedEvent. A collapsed panel
    // shows no editor, so it counts as "this editor isn't active" for the auto-open gate below — switching
    // to the Playlists tab then just shows the grid. Seeded false (assume collapsed) until the host answers
    // the EditorPanelStateRequestedEvent in InitialiseAsync, so a stale default can't auto-open prematurely.
    private readonly BehaviorSubject<bool> _editorPanelExpanded = new(false);
    // The source AudioMuse enumerates its ids from — it browses the library over the embedded Subsonic
    // server, so the returned song ids belong to whichever source backs that library. Captured from the
    // library seam rather than naming a plugin, so this stays correct as sources change.
    private readonly SourceId? _librarySourceId;
    private readonly ILogger<PlaylistsEditorViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Func<TrackCollectionSnapshot, PlaylistViewModel> _playlistFactory;
    private readonly ISmartPlaylistRefresher _refresher;
    private readonly Subject<PlaylistViewModel?> _reloadSelectedTracks = new();
    private readonly ISmartPlaylistEditorLauncher _smartEditorLauncher;
    private readonly Dictionary<SourceId, ITrackSource> _trackSources;
    private CancellationTokenSource? _generateCts;
    private bool _isAiPanelOpen;

    private PlaylistViewModel? _selectedPlaylist;

    // The initial load auto-selects the first playlist so the editor isn't empty — but that programmatic
    // selection must NOT auto-open it in the Playlists tab: on launch the tab should show the grid, not jump
    // into the top playlist. Set when that auto-selection is made, and consumed (once) by the auto-open
    // pipeline so exactly that one selection is skipped; every later, user-driven selection opens as normal.
    private bool _suppressInitialAutoOpen;

    public PlaylistsEditorViewModel(
        IMemoryMessageBus messageBus,
        ILogger<PlaylistsEditorViewModel> logger,
        AudioMuseClient audioMuseClient,
        IEnumerable<ITrackSource> trackSources,
        IEnumerable<ILibrarySource> librarySources,
        ISmartPlaylistEditorLauncher smartEditorLauncher,
        ISmartPlaylistRefresher refresher,
        Func<TrackCollectionSnapshot, PlaylistViewModel> playlistFactory,
        IDispatcher dispatcher,
        IScheduler uiScheduler)
        : base(dispatcher)
    {
        _logger = logger;
        _messageBus = messageBus;
        _audioMuseClient = audioMuseClient;
        IsAiAvailable = audioMuseClient.IsConfigured;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _librarySourceId = librarySources.FirstOrDefault()?.SourceId;
        _smartEditorLauncher = smartEditorLauncher;
        _refresher = refresher;
        _playlistFactory = playlistFactory;

        NewPlaylistCommand = ReactiveCommand.Create(NewPlaylist);
        NewSmartPlaylistCommand = ReactiveCommand.CreateFromTask(NewSmartPlaylistAsync);
        // Built-in (system-generated) playlists are re-seeded on every launch, so duplicating one is
        // pointless — gate the command so the button disables for them.
        var canCopy = this.WhenAnyValue(x => x.SelectedPlaylist).Select(p => p is { IsBuiltIn: false });
        CopyPlaylistCommand = ReactiveCommand.Create(CopyPlaylist, canCopy);
        // Built-in (system-generated) playlists are re-seeded on every launch, so deleting one is
        // pointless — it reappears next start. Gate the command so they can't be removed.
        var canRemove = this.WhenAnyValue(x => x.SelectedPlaylist).Select(p => p is { IsBuiltIn: false });
        RemovePlaylistCommand = ReactiveCommand.CreateFromTask(RemovePlaylistAsync, canRemove);
        ToggleAiPanelCommand = ReactiveCommand.Create(ToggleAiPanel);

        var canEditSmart = this.WhenAnyValue(x => x.SelectedPlaylist)
            .Select(p => p?.CanEditDefinition ?? false);
        EditSmartPlaylistCommand = ReactiveCommand.CreateFromTask(EditSmartPlaylistAsync, canEditSmart);

        var isSmartSelected = this.WhenAnyValue(x => x.SelectedPlaylist).Select(p => p?.IsSmart ?? false);
        ConvertToStaticPlaylistCommand = ReactiveCommand.Create(ConvertToStaticPlaylist, isSmartSelected);

        var canGenerate = this.WhenAnyValue(
            x => x.AiPrompt,
            x => x.IsGenerating,
            x => x.IsAiAvailable,
            (prompt, generating, available) => available && !string.IsNullOrWhiteSpace(prompt) && !generating);
        GeneratePlaylistCommand = ReactiveCommand.CreateFromTask(GeneratePlaylistAsync, canGenerate);
        CancelGenerateCommand = ReactiveCommand.Create(CancelGenerate);

        _messageBus.Subscribe<PlaylistsAddedEvent>(PlaylistsAdded);
        _messageBus.Subscribe<PlaylistAddedEvent>(PlaylistAdded);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<PlaylistRemovedEvent>(PlaylistRemoved);
        _messageBus.Subscribe<SelectedPluginChangedEvent>(e => _activePluginName.OnNext(e.PluginName));
        _messageBus.Subscribe<AudioMuseSettingsChangedEvent>(RefreshAiAvailability);
        _messageBus.Subscribe<EditorPanelExpandedChangedEvent>(e => _editorPanelExpanded.OnNext(e.IsExpanded));

        // Drive the bottom track list off selection changes and explicit reloads (PlaylistUpdated).
        // Switch() cancels the in-flight load when a newer one arrives, so a slow resolve can't write
        // stale rows into the list the newer load owns — no manual generation/lock needed.
        this.WhenAnyValue(x => x.SelectedPlaylist)
            .Merge(_reloadSelectedTracks)
            .ObserveOn(uiScheduler)
            .Select(playlist => Observable
                .FromAsync(token => LoadSelectedTracksAsync(playlist, token))
                .Catch((Exception ex) =>
                {
                    // Handle the failure of a single load here so it never reaches the outer Subscribe —
                    // an OnError there is terminal and would tear the whole pipeline down. Cancellation
                    // (a superseded load) is expected and stays quiet.
                    if (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Failed to load tracks for the selected playlist");
                    }

                    return Observable.Empty<Unit>();
                }))
            .Switch()
            .Subscribe();

        // Keep the Playlists tab in step with the editor's selection when that tab is the one in front and
        // this editor is the active panel — matching the explicit "Open in Playlists Tab" button.
        // CombineLatest fires on any input, so it covers picking a different playlist while the tab is
        // showing, the tab becoming active (on launch or a tab switch), this editor becoming the selected
        // editor, and the panel being expanded — each re-opens the already-selected playlist.
        // DistinctUntilChanged collapses repeated broadcasts so the same state isn't re-opened twice.
        // The editorActive gate (selected AND expanded) is what keeps the auto-open from firing when this
        // editor isn't really in front: switching to the Playlists tab while another editor (Settings,
        // Themes, …) is selected — or while the panel is collapsed — must just show the grid, not jump
        // into the selected playlist. Collapse counts as "not active" because a collapsed panel shows no
        // editor; the editor icon stays selected so the right editor reappears on expand.
        var editorActive = this.WhenAnyValue(x => x.IsSelected)
            .CombineLatest(_editorPanelExpanded, (selected, expanded) => selected && expanded)
            .DistinctUntilChanged();

        this.WhenAnyValue(x => x.SelectedPlaylist)
            .CombineLatest(
                _activePluginName.DistinctUntilChanged(),
                editorActive,
                (playlist, activePlugin, active) => (playlist, activePlugin, active))
            .ObserveOn(uiScheduler)
            .Where(x => x.active
                        && x.playlist is not null
                        && x.activePlugin == x.playlist.Snapshot.SourcePluginName
                        && !ConsumeInitialAutoOpenSuppression())
            .Select(x => Observable
                .FromAsync(() => OpenPlaylistInTabAsync(x.playlist!))
                .Catch((Exception ex) =>
                {
                    _logger.LogError(ex, "Failed to open the selected playlist in the Playlists tab");
                    return Observable.Empty<Unit>();
                }))
            .Switch()
            .Subscribe();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.Playlist;

    public override string FriendlyName => "Playlists";

    public override string EditorName => "Playlists";

    public override bool IsTabEditor => true;

    public override bool Resizable => true;

    public ObservableCollection<PlaylistViewModel> Playlists { get; } = [];

    public PlaylistViewModel? SelectedPlaylist
    {
        get => _selectedPlaylist;
        // RaiseAndSetIfChanged ignores no-op writes (the ListBox re-asserts SelectedItem while recycling
        // containers during a scroll), so the load pipeline driven off this property only fires on a
        // genuine selection change.
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedPlaylist, value);
            this.RaisePropertyChanged(nameof(IsSelectedPlaylistEditable));
        }
    }

    // A manual playlist accepts track edits (add/remove/reorder); a smart playlist's tracks come from its
    // query, so its track list is read-only. An imported playlist is read-only too: it mirrors a linked
    // .m3u8, so its rows aren't added/reordered/removed here. Drives the drop target and the per-track
    // delete button.
    public bool IsSelectedPlaylistEditable => _selectedPlaylist is { IsSmart: false, IsImported: false };

    public ObservableCollection<TrackItemViewModel> PlaylistTracks { get; } = [];

    /// <summary>
    ///     Set by the View so the ViewModel can request confirmation without taking a UI dependency.
    ///     Returns true if the user confirmed, false otherwise.
    /// </summary>
    public Func<Task<bool>>? ConfirmDeletePlaylist { get; set; }

    /// <summary>
    ///     Set by the View to scroll a playlist into view in the ListBox when it is selected.
    /// </summary>
    public Action<PlaylistViewModel>? ScrollPlaylistIntoView { get; set; }

    /// <summary>
    ///     Set by the View to focus the AI prompt TextBox when the panel opens.
    /// </summary>
    public Action? FocusAiPrompt { get; set; }


    // Internal panel-open state. The view doesn't bind this directly — it binds AiPanelMaxHeight, which
    // this setter notifies — so it stays private.
    private bool IsAiPanelOpen
    {
        get => _isAiPanelOpen;
        set
        {
            this.RaiseAndSetIfChanged(ref _isAiPanelOpen, value);
            this.RaisePropertyChanged(nameof(AiPanelMaxHeight));
        }
    }

    // Drives the MaxHeight animation in the view — 0 collapses, 160 expands (fits TextBox + controls row + error label).
    public double AiPanelMaxHeight => _isAiPanelOpen ? 160 : 0;

    public string? AiError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string AiPrompt
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool IsGenerating
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Mirrors AudioMuseClient.IsConfigured (AudioMuse enabled AND a URL set). Gates the "Generate with AI"
    // button's visibility and the generate command, so nothing reaches AudioMuse while it's disabled.
    public bool IsAiAvailable
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand NewPlaylistCommand { get; }

    public ICommand NewSmartPlaylistCommand { get; }

    public ICommand EditSmartPlaylistCommand { get; }

    public ICommand ConvertToStaticPlaylistCommand { get; }

    public ICommand CopyPlaylistCommand { get; }

    public ICommand RemovePlaylistCommand { get; }

    public ICommand ToggleAiPanelCommand { get; }

    public ICommand GeneratePlaylistCommand { get; }

    public ICommand CancelGenerateCommand { get; }

    public override Task InitialiseAsync()
    {
        _messageBus.PublishLatest(new MediaLibraryRequestItemsEvent(MediaLibraryIds.PlaylistMediaLibraryId), MediaLibraryIds.PlaylistMediaLibraryId);

        // Ask the host which tab is in front: at launch the SelectedPluginChangedEvent may have been
        // published before this editor subscribed (or not at all for the default tab), so without this
        // the auto-open wouldn't know the Playlists tab is already showing.
        _messageBus.Publish(new SelectedPluginRequestedEvent());

        // Likewise ask whether the editor panel is expanded: the host restores the collapse state from
        // config silently at startup, so without this the auto-open gate would sit on its seeded default.
        _messageBus.Publish(new EditorPanelStateRequestedEvent());
        return Task.CompletedTask;
    }

    // Builds the bottom track list from resolved tracks. Resolving here (not just relying on the
    // media library having pre-resolved) makes the display correct regardless of load timing: a row
    // is only created once its ITrack is in hand, so the non-reactive TrackItemViewModel.Name never
    // shows a raw id. Driven on the UI scheduler by the Switch() pipeline, which cancels this token when
    // a newer load supersedes it — so a stale, slow resolve stops before writing into the new list.
    private async Task LoadSelectedTracksAsync(PlaylistViewModel? playlist, CancellationToken token)
    {
        PlaylistTracks.Clear();

        if (playlist is null)
        {
            return;
        }

        // Re-run a smart playlist's query each time it's selected so the track list reflects the current
        // library, adopting the fresh snapshot; a no-op for manual playlists. Display comes from each row's
        // denormalised columns, so no per-track resolution is needed here.
        var refreshed = (PlaylistSnapshot)await _refresher.RefreshAsync(playlist.Snapshot);
        token.ThrowIfCancellationRequested();
        playlist.Snapshot = refreshed;

        // Smart-playlist rows are read-only (no delete, no drag): their membership comes from the query.
        var editable = !playlist.IsSmart;

        foreach (var row in refreshed.Rows)
        {
            token.ThrowIfCancellationRequested();
            PlaylistTracks.Add(new TrackItemViewModel(row, DeleteTrack, editable));
        }
    }

    public void AddTrack(PlaylistTrack track, int? position = null)
    {
        if (_selectedPlaylist is null)
        {
            return;
        }

        var item = new TrackItemViewModel(PlaylistTrackSnapshot.From(track), DeleteTrack);
        if (position.HasValue)
        {
            PlaylistTracks.Insert(position.Value, item);
        }
        else
        {
            PlaylistTracks.Add(item);
        }

        SaveTrackEdits(_selectedPlaylist);
    }

    public void MoveTrack(TrackItemViewModel oldTrackPosition, TrackItemViewModel? newTrackPosition, bool insertBefore)
    {
        if (TrackReorder.Plan(PlaylistTracks, oldTrackPosition, newTrackPosition, insertBefore) is not { } move)
        {
            return;
        }

        PlaylistTracks.Move(move.OldIndex, move.NewIndex);

        if (_selectedPlaylist is not null)
        {
            SaveTrackEdits(_selectedPlaylist);
        }
    }

    // Publishes the current PlaylistTracks order as an immutable save for the selected playlist. The rows'
    // Index is re-derived from list position, so add / move / delete all persist through this one path
    // without mutating any shared entity.
    private void SaveTrackEdits(PlaylistViewModel playlist)
        => _messageBus.Publish(new SavePlaylistEvent(playlist.Snapshot.ToWrite(tracks: CurrentRows())));

    private ImmutableArray<PlaylistTrackSnapshot> CurrentRows()
        =>
        [
            .. PlaylistTracks.Select((t, i) => t.Row with
            {
                Index = i
            })
        ];

    private void ToggleAiPanel()
    {
        IsAiPanelOpen = !IsAiPanelOpen;
        if (IsAiPanelOpen)
        {
            FocusAiPrompt?.Invoke();
        }
    }

    // AudioMuse's enable flag lives in another module; mirror the client's live view of it so the AI
    // generator button appears/disappears the instant the user toggles it in Settings — without reopening
    // this editor. The client is an injected dependency, so it subscribed (in its ctor) before this editor
    // did; its handler has already applied the new settings when this reads IsConfigured. Collapse the
    // panel if AI just became unavailable so no orphaned prompt is left open.
    private void RefreshAiAvailability(AudioMuseSettingsChangedEvent e)
    {
        OnUi(() =>
        {
            IsAiAvailable = _audioMuseClient.IsConfigured;
            if (!IsAiAvailable)
            {
                IsAiPanelOpen = false;
            }
        });
    }

    private void CancelGenerate()
    {
        _generateCts?.Cancel();
    }

    private async Task GeneratePlaylistAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _generateCts = cts;

        IsGenerating = true;
        AiError = null;
        try
        {
            var songs = await _audioMuseClient.GeneratePlaylistAsync(AiPrompt, cts.Token);
            _logger.LogInformation("AudioMuse returned {Count} songs", songs.Count);
            if (songs.Count == 0)
            {
                AiError =
                    "AudioMuse returned no songs. Check that the library has been analysed and an AI provider is configured.";
                return;
            }

            var songIds = songs.Select(s => s.ItemId).ToList();
            _logger.LogDebug("First 3 item_ids from AudioMuse: {Ids}", string.Join(", ", songIds.Take(3)));

            var trackIds = songIds
                .Select(s => TrackId.TryParse(s, out var tid) ? (TrackId?)tid : null)
                .Where(t => t.HasValue)
                .Select(t => t!.Value)
                .ToList();

            _logger.LogInformation("Parsed {Parsed}/{Total} AudioMuse IDs as Aurena TrackIds", trackIds.Count,
                songIds.Count);

            if (trackIds.Count == 0)
            {
                AiError =
                    $"AudioMuse returned songs but their IDs don't match Aurena's format. First ID received: '{songIds.FirstOrDefault()}'. Make sure Aurena's Subsonic server is enabled so AudioMuse enumerates this library.";
                return;
            }

            if (_librarySourceId is not { } sourceId || !_trackSources.TryGetValue(sourceId, out var trackSource))
            {
                AiError = "The library track source is not available.";
                return;
            }

            var resolvedTracks = await trackSource.ResolveManyAsync(trackIds.ConvertAll(id => id.ToString()));

            var trackMap = resolvedTracks.ToDictionary(t => t.Id.ToString());

            _logger.LogInformation("Resolved {Found}/{Requested} tracks from database",
                trackMap.Count, trackIds.Count);

            var playlistTracks = songIds
                .Select((id, i) =>
                {
                    if (!trackMap.TryGetValue(id, out var t))
                    {
                        return null;
                    }

                    var row = PlaylistTrack.Describing(t);
                    row.Index = i;
                    return row;
                })
                .Where(pt => pt is not null)
                .Cast<PlaylistTrack>()
                .ToList();

            if (playlistTracks.Count == 0)
            {
                AiError = "Songs were returned but none matched tracks in Aurena's library.";
                return;
            }

            var name = AiPrompt.Length > 50 ? AiPrompt[..50] + "…" : AiPrompt;
            var rows = playlistTracks.Select(PlaylistTrackSnapshot.From).ToImmutableArray();

            _messageBus.Publish(new AddPlaylistEvent(
                new PlaylistWrite(PlaylistId.Generate(), name, default, null, rows)));

            AiPrompt = string.Empty;
            IsAiPanelOpen = false;
        }
        catch (OperationCanceledException)
        {
            // User cancelled — no action needed.
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            AiError = "AudioMuse refused the connection — check the API token under Settings → AI.";
            _logger.LogWarning("AudioMuse returned 401 Unauthorized");
        }
        catch (HttpRequestException ex)
        {
            // The status code goes to the log, not to the reader: a bare 502 tells them nothing they can
            // act on, and the two things they can act on are the address and whether the server is up.
            AiError = "Could not reach AudioMuse — check it is running, and check the address under Settings → AI.";
            _logger.LogError(ex, "AudioMuse request failed");
        }
        catch (Exception ex)
        {
            AiError = "Generation failed — see logs for details.";
            _logger.LogError(ex, "AudioMuse playlist generation failed");
        }
        finally
        {
            _generateCts = null;
            IsGenerating = false;
        }
    }

    private void NewPlaylist()
        => _messageBus.Publish(new AddPlaylistEvent(
            new PlaylistWrite(PlaylistId.Generate(), "New Playlist", default, null, [])));

    private async Task NewSmartPlaylistAsync()
    {
        var result = await _smartEditorLauncher.LaunchAsync("New Smart Playlist", null);
        if (result is null)
        {
            return;
        }

        _messageBus.Publish(new AddPlaylistEvent(
            new PlaylistWrite(PlaylistId.Generate(), result.Name, default, result.DefinitionJson, [])));
    }

    private async Task EditSmartPlaylistAsync()
    {
        if (SelectedPlaylist is not { CanEditDefinition: true } selected)
        {
            return;
        }

        var snapshot = selected.Snapshot;
        var result = await _smartEditorLauncher.LaunchAsync(snapshot.Name, snapshot.SmartRules);
        if (result is null)
        {
            return;
        }

        _messageBus.Publish(new SavePlaylistEvent(
            new PlaylistWrite(snapshot.Id, result.Name, snapshot.Version, result.DefinitionJson, snapshot.Rows)));
    }

    // Snapshots a smart (or built-in) playlist's current tracks into a new manual playlist, giving the
    // user an editable starting point they can reorder and prune. The copy has no definition, so it is
    // an ordinary static playlist.
    private void ConvertToStaticPlaylist()
    {
        if (SelectedPlaylist is not { IsSmart: true } selected)
        {
            return;
        }

        var source = selected.Snapshot;

        _messageBus.Publish(new AddPlaylistEvent(
            new PlaylistWrite(PlaylistId.Generate(), $"{source.Name} (static)", default, null, ClonedRows(source))));
    }

    // True (once) while the initial auto-selection's auto-open should be skipped, resetting the flag as it
    // reads it. Placed after the active/plugin gate in the Where, so it is only consumed by the emission that
    // would actually have opened — the launch one — leaving every later user selection to open normally.
    private bool ConsumeInitialAutoOpenSuppression()
    {
        if (!_suppressInitialAutoOpen)
        {
            return false;
        }

        _suppressInitialAutoOpen = false;
        return true;
    }

    private async Task OpenPlaylistInTabAsync(PlaylistViewModel playlist)
    {
        // Re-run a smart playlist's query so the opened tab reflects the current library, adopting the fresh
        // snapshot; a no-op for manual playlists.
        var refreshed = (PlaylistSnapshot)await _refresher.RefreshAsync(playlist.Snapshot);
        playlist.Snapshot = refreshed;

        _messageBus.PublishLatest(new OpenCollectionEvent(refreshed, PluginName: refreshed.SourcePluginName));
    }

    // Fresh row copies (new identity, same keys + display facts) for duplicating a playlist's tracks.
    private static ImmutableArray<PlaylistTrackSnapshot> ClonedRows(PlaylistSnapshot source)
        =>
        [
            .. source.Rows.Select(r => r with
            {
                Id = PlaylistTrackId.Generate()
            })
        ];

    private void CopyPlaylist()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        var source = SelectedPlaylist.Snapshot;

        // A (user) smart playlist copies its query (and no rows); a manual playlist copies its tracks.
        // Either way the copy is a fresh, editable, non-built-in playlist. Built-ins are gated out.
        var rows = source.IsSmart ? [] : ClonedRows(source);

        _messageBus.Publish(new AddPlaylistEvent(
            new PlaylistWrite(PlaylistId.Generate(), $"{source.Name} (copy)", default, source.SmartRules, rows)));
    }

    private async Task RemovePlaylistAsync()
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        if (ConfirmDeletePlaylist is not null)
        {
            var confirmed = await ConfirmDeletePlaylist();
            if (!confirmed)
            {
                return;
            }
        }

        _messageBus.Publish(new RemovePlaylistEvent(SelectedPlaylist.Snapshot.Id));
    }

    private void PlaylistsAdded(PlaylistsAddedEvent e)
    {
        RunOnUi(() =>
        {
            try
            {
                Playlists.AddRange(e.Playlists
                    .Where(a => Playlists.All(p => p.Snapshot.Id != a.Id))
                    .Select(a => _playlistFactory(a)));

                if (SelectedPlaylist is null && Playlists.FirstOrDefault() is { } first)
                {
                    // Programmatic selection so the editor isn't empty — but the tab must stay on the grid on
                    // launch, so flag this one selection for the auto-open pipeline to skip.
                    _suppressInitialAutoOpen = true;
                    SelectedPlaylist = first;
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to load playlists into editor");
            }
        });
    }

    private void PlaylistAdded(PlaylistAddedEvent e)
    {
        RunOnUi(() =>
        {
            var playlistVm = _playlistFactory(e.Playlist);
            Playlists.Add(playlistVm);

            SelectedPlaylist = playlistVm;
            ScrollPlaylistIntoView?.Invoke(playlistVm);
        });
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        if (_selectedPlaylist is null || e.Playlist.Id != _selectedPlaylist.Snapshot.Id)
        {
            return;
        }

        RunOnUi(() =>
        {
            // The selection may have moved between the guard above and this dispatch; only refresh if
            // the updated playlist is still the one on screen.
            var selected = _selectedPlaylist;
            if (selected is null || e.Playlist.Id != selected.Snapshot.Id)
            {
                return;
            }

            // Adopt the updated snapshot so the next save carries its current concurrency version, not the
            // stale one this editor loaded. For this editor's own saves it re-adopts the just-persisted
            // snapshot; for an external (Subsonic) change it swaps in the reloaded, re-resolved copy.
            selected.Snapshot = e.Playlist;

            // Same selection, new content — push it through the load pipeline so it goes through the
            // same Switch()/cancellation path as a selection change.
            _reloadSelectedTracks.OnNext(selected);
        });
    }

    private void PlaylistRemoved(PlaylistRemovedEvent e)
    {
        RunOnUi(() =>
        {
            var playlist = Playlists.FirstOrDefault(p => p.Snapshot.Id == e.Id);
            if (playlist is null)
            {
                return;
            }

            var index = Playlists.IndexOf(playlist);
            Playlists.Remove(playlist);

            if (SelectedPlaylist == playlist)
            {
                SelectedPlaylist = Playlists.Count > 0
                    ? Playlists[Math.Max(0, index - 1)]
                    : null;
            }
        });
    }

    private void DeleteTrack(TrackItemViewModel track)
    {
        if (SelectedPlaylist is null)
        {
            return;
        }

        PlaylistTracks.Remove(track);
        SaveTrackEdits(SelectedPlaylist);
    }
}