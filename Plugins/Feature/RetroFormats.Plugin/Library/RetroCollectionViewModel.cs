// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Library.Artwork;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroCollectionViewModel : ViewModelBase
{
    private readonly Func<RetroCollectionId, Task<RetroTrackCollection?>> _hydrate;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;

    private readonly Func<IReadOnlyCollection<TrackId>>? _selectedTrackIds;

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
        Func<IReadOnlyCollection<TrackId>>? selectedTrackIds = null,
        bool useMachineArtwork = false)
    {
        Summary = summary;
        _hydrate = hydrate;
        _mediaPoolService = mediaPoolService;
        _messageBus = messageBus;
        _selectedTrackIds = selectedTrackIds;

        // The distinct machines that have tile artwork (Unknown / not-yet-illustrated machines drop out).
        ArtworkPlatforms = summary.Platforms.IsDefaultOrEmpty
            ? []
            : [.. summary.Platforms.Where(MachineArtwork.HasArtwork)];
        ShowMachineArtwork = useMachineArtwork && ArtworkPlatforms.Count > 0;
        SelectCommand = ReactiveCommand.Create(() => { });
        RevealLocationCommand = ReactiveCommand.Create(RevealLocation);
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

    /// <summary>Contributed menu entries for this collection; empty when no plugin contributes one.</summary>
    public IReadOnlyList<CollectionContextActionViewModel> ContextActions { get; }

    /// <summary>
    ///     Set by the view to raise the delete confirmation dialog (owned by a control, so it can't live in the
    ///     view-model). Null falls back to a files-and-all delete without a prompt, matching the album path.
    /// </summary>
    public Func<Task<DeleteCollectionOptions?>>? ConfirmDelete { get; set; }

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
            var result = await ConfirmDelete();
            if (result is null)
            {
                return;
            }

            options = result;
        }
        else
        {
            options = new DeleteCollectionOptions(true);
        }

        _messageBus.Publish(new DeleteCollectionRequestEvent(Id, options.DeleteFiles));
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