// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroCollectionViewModel : ViewModelBase
{
    private readonly Func<RetroCollectionId, Task<RetroTrackCollection?>> _hydrate;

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
        Func<IReadOnlyCollection<TrackId>>? selectedTrackIds = null)
    {
        Summary = summary;
        _hydrate = hydrate;
        _selectedTrackIds = selectedTrackIds;
        SelectCommand = ReactiveCommand.Create(() => { });

        // Whatever another plugin contributes to a collection's menu — "Export…" when AudioTransformation is
        // present, nothing when it is not, which is what makes the entry absent without this plugin naming it.
        // CanExecute is asked with a track-less stand-in, all the contract promises it (§17.6).
        var tracklessCollection = new RetroTrackCollection { CollectionId = (Guid)summary.Id, Name = Name };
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

    /// <summary>Contributed menu entries for this collection; empty when no plugin contributes one.</summary>
    public IReadOnlyList<CollectionContextActionViewModel> ContextActions { get; }

    /// <summary>Drives the menu button's visibility — no contributed actions, no button.</summary>
    public bool HasContextActions => ContextActions.Count > 0;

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
