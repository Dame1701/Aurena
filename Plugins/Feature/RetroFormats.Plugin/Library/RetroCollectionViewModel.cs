// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.Workflow.Abstractions;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Library.Artwork;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroCollectionViewModel : ViewModelBase
{
    private readonly IFolderContentRemover _folderContentRemover;
    private readonly Func<RetroCollectionId, Task<RetroTrackCollection?>> _hydrate;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    private readonly Func<IReadOnlyCollection<TrackId>>? _selectedTrackIds;
    private readonly IWorkflowEngine _workflowEngine;

    /// <param name="selectedTrackIds">
    ///     What the user has selected in the track list, read when the menu runs rather than when it is built —
    ///     the view-model outlives any one selection. Null from the grid, which has no rows to select, and an
    ///     empty result means "the whole collection".
    /// </param>
    public RetroCollectionViewModel(
        RetroCollectionSummary summary,
        IReadOnlyList<ICollectionContextAction> collectionActions,
        Func<RetroCollectionId, Task<RetroTrackCollection?>> hydrate,
        IMediaPoolService mediaPoolService,
        IMemoryMessageBus messageBus,
        IWorkflowEngine workflowEngine,
        IFolderContentRemover folderContentRemover,
        Func<IReadOnlyCollection<TrackId>>? selectedTrackIds = null,
        bool useMachineArtwork = false)
    {
        Summary = summary;
        _hydrate = hydrate;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _workflowEngine = workflowEngine;
        _folderContentRemover = folderContentRemover;
        _selectedTrackIds = selectedTrackIds;

        // The distinct machines that have tile artwork (Unknown / not-yet-illustrated machines drop out).
        ArtworkPlatforms = summary.Platforms.IsDefaultOrEmpty
            ? []
            : [.. summary.Platforms.Where(MachineArtwork.HasArtwork)];
        ShowMachineArtwork = useMachineArtwork && ArtworkPlatforms.Count > 0;
        SelectCommand = ReactiveCommand.Create(() => { });
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);
        AnalyseLoudnessCommand = ReactiveCommand.CreateFromTask(AnalyseLoudnessAsync);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeleteCollectionAsync);

        // Whatever another plugin contributes to a collection's menu — "Export…" when AudioTransformation is
        // present, nothing when it is not, which is what makes the entry absent without this plugin naming it.
        // CanExecute is asked with a track-less stand-in, all the contract promises it (§17.6).
        var tracklessCollection = new RetroTrackCollection
        {
            CollectionId = (Guid)summary.Id,
            Name = Name
        };
        ContextActions =
        [
            .. collectionActions
                .Where(a => a.CanExecute(tracklessCollection))
                .Select(a => CollectionContextActionViewModel.For(a, HydrateForContextActionAsync))
        ];
    }

    public RetroCollectionSummary Summary { get; }
    public RetroCollectionId Id => Summary.Id;
    public string Name => RetroCollectionNaming.DisplayName(Summary.CustomName, Summary.Name);
    public int TrackCount => Summary.TrackCount;
    public ReactiveCommand<Unit, Unit> SelectCommand { get; }

    /// <summary>The illustrated machines this collection spans, in enum order — drives the tile's artwork.</summary>
    public IReadOnlyList<ComputerPlatform> ArtworkPlatforms { get; }

    /// <summary>True when the machine-artwork toggle is on and at least one machine here has artwork.</summary>
    public bool ShowMachineArtwork { get; }

    /// <summary>The generic retro icon shows whenever the machine artwork does not.</summary>
    public bool ShowFallbackIcon => !ShowMachineArtwork;

    /// <summary>Opens the collection's folder in the OS file browser — a retro-owned action, always present.</summary>
    public ICommand RevealLocationCommand { get; }

    /// <summary>Removes the collection from the library (and optionally its files) — a retro-owned action.</summary>
    public ICommand DeleteCommand { get; }

    /// <summary>Deep-measures this collection's loudness in the background — a retro-owned action.</summary>
    public ICommand AnalyseLoudnessCommand { get; }

    /// <summary>
    ///     Bumped once each time a loudness analysis of this collection completes; the artwork-flash overlay
    ///     animates on the change. A monotonic token (not a bool) so consecutive runs each replay the flash.
    ///     Mirrors <c>AlbumGridItemViewModel.FlashToken</c>. Callers marshal onto the UI thread — see
    ///     <see cref="FlashArtwork" />.
    /// </summary>
    public int FlashToken
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Contributed menu entries for this collection; empty when no plugin contributes one.</summary>
    public IReadOnlyList<CollectionContextActionViewModel> ContextActions { get; }

    /// <summary>
    ///     Set by the view to raise the delete confirmation dialog (owned by a control, so it can't live in the
    ///     view-model), handed what the collection's folder holds that the collection does not own so it can
    ///     warn before anything is destroyed. Null falls back to deleting the collection's own modules without
    ///     a prompt, matching the album path.
    /// </summary>
    public Func<FolderContentReport, Task<DeleteCollectionOptions?>>? ConfirmDelete { get; set; }

    /// <summary>
    ///     Pulse the artwork to acknowledge a completed analysis. Call on the UI thread: the bus handlers that
    ///     drive it marshal through their view-model's <c>OnUi</c> first.
    /// </summary>
    public void FlashArtwork() => FlashToken++;

    // Deep-measure this one collection, from its own menu — the same engine node the Scan tab's per-pool sweep
    // runs, scoped to this collection and forced: an explicit request means "measure it now", where a sweep
    // skips what it has already done. Only the collection id crosses into the workflow; the node re-derives
    // the modules when it runs, so a replay after a restart measures what the collection holds then.
    //
    // Deliberately NOT on the media-library scan lane: the point of the action is a quick answer for one
    // collection while the long library scan grinds on behind it, and claiming that lane would queue it behind
    // the very scan the user is stepping around. It takes a scan slot and runs alongside instead — the two
    // analyses measure different subsongs (each synthesised by its own provider instance, as the sweep's own
    // parallel groups already are), and the loudness store serialises its own writes. The key it does take is
    // this collection's own, so a double-click can't measure it twice at once.
    //
    // Nothing here refreshes the UI: each measurement publishes TrackLoudnessChangedEvent and the open track
    // list updates the subsong row in place.
    private async Task AnalyseLoudnessAsync() =>
        await _workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Analyse loudness — {Name}",
            [
                new WorkflowNodeDefinition(
                    ScopedLoudnessAnalysisNodeParameters.NodeName,
                    new ScopedLoudnessAnalysisNodeParameters(RetroTrack.Source, Id.ToString(), true))
            ],
            new WorkflowResourceKey($"analyse-loudness:{Id}")));

    private void RevealLocation()
    {
        var path = Summary.MediaPoolId is { } poolId
            ? _mediaPoolService.Resolve(poolId, Summary.DirectoryPath)
            : Summary.DirectoryPath;
        FileUtilities.OpenFolder(path);
    }

    // Confirms (when the view supplied a prompt), then publishes the request; RetroMediaLibrary — the single
    // retro bus subscriber — does the DB + file work on its serial lane. Mirrors AlbumGridItemViewModel.
    private async Task DeleteCollectionAsync()
    {
        DeleteCollectionOptions options;
        if (ConfirmDelete is not null)
        {
            var result = await ConfirmDelete(await InspectFolderAsync());
            if (result is null)
            {
                return;
            }

            options = result;
        }
        else
        {
            // No view to confirm with (headless): take the collection's own modules and leave anything else in
            // the folder standing — the half of the choice that cannot destroy someone else's content unasked.
            options = new DeleteCollectionOptions(FileDeletionScope.OwnedFilesOnly);
        }

        _messageBus.Publish(new DeleteCollectionRequestEvent(Id, options.Scope));
    }

    // What the collection's folder holds that the collection does not own, for the confirmation to warn
    // about. The grid tile holds a track-less summary, so it is hydrated to learn which modules are ours.
    private async Task<FolderContentReport> InspectFolderAsync()
    {
        if (Summary.MediaPoolId is not { } poolId || await _hydrate(Id) is not { } hydrated)
        {
            return FolderContentReport.Empty;
        }

        return await _folderContentRemover.InspectAsync(
            _mediaPoolService.Resolve(poolId, Summary.DirectoryPath),
            RetroFileInventory.OwnedPaths(hydrated.OrderedTracks, _mediaPoolService));
    }

    // Loads the collection with its tracks for a contributor. The grid tile holds a track-less summary, so a
    // contributor handed that would find nothing to export. Null when the collection has gone since the menu
    // opened, in which case the action does not run.
    private async Task<CollectionContextInfo?> HydrateForContextActionAsync()
    {
        var hydrated = await _hydrate(Id);
        return hydrated is null
            ? null
            : new CollectionContextInfo(hydrated, SelectedTrackIds: _selectedTrackIds?.Invoke());
    }
}