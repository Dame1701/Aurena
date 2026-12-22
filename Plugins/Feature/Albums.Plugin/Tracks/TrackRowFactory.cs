// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Albums.Plugin.Data.Models;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Extensions;
using Aurena.Core.Models;
using Aurena.Extensibility;
using Aurena.UI.Common;
using Aurena.UI.TrackList;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// What a row's buttons ask the list to do. The list owns the answers (reordering, the editor, the info
// dialog); the factory only wires each one to the row it builds.
internal sealed record TrackRowActions(
    IObservable<bool> CanReorder,
    Action<TrackViewModel> MoveUp,
    Action<TrackViewModel> MoveDown,
    Action<TrackViewModel> OpenSidecarEditor,
    Func<TrackViewModel, Task> ShowInfo);

// Builds one row of the album's track list: the file-type badge, context actions, the row's commands, and the
// loudness, rating and favourite it shows -- the last two written straight back through their services when
// the user changes them. The list view model decides which tracks to show and what the row actions do.
internal sealed class TrackRowFactory(
    IBadgeRegistry badgeRegistry,
    TrackContextActions contextActions,
    IRatingService ratingService,
    IFavouriteService favouriteService,
    ILoudnessService loudnessService,
    ILogger logger)
{
    // index is the track's position in the shown collection (OrderedTracks), which the row list mirrors --
    // NOT AlbumTrack.Index, which is the tag track-number (1-based, often non-contiguous). The context
    // actions (enqueue) must carry the position that indexes the collection, or they'd act on the wrong track.
    // The write-back subscriptions go into writeBacks, which the caller disposes when the rows are replaced.
    internal TrackViewModel Create(
        AlbumTrack track, int index, TrackCollection? album, TrackRowActions actions, CompositeDisposable writeBacks)
    {
        var row = new TrackViewModel(
            track,
            self => new TrackRowCommands(
                ReactiveCommand.Create(() => actions.MoveUp(self), actions.CanReorder),
                ReactiveCommand.Create(() => actions.MoveDown(self), actions.CanReorder),
                ReactiveCommand.Create(() => actions.OpenSidecarEditor(self)),
                ReactiveCommand.CreateFromTask(() => actions.ShowInfo(self))))
        {
            Format = badgeRegistry.ForFileExtension(track.FilePath),
            ContextActions = album is null ? [] : contextActions.Build(track, album, index)
        };

        row.Loudness = loudnessService.GetLoudness(track.SourceId, track.Id);

        row.Rating = ratingService.GetRating(track.SourceId, track.Id);
        WriteBack(row, x => x.Rating, "persist track rating", writeBacks,
            rating => ratingService.SetRatingAsync(track.SourceId, track.Id, rating));

        row.IsFavourite = favouriteService.IsFavourite(track.SourceId, track.Id);
        WriteBack(row, x => x.IsFavourite, "persist track favourite", writeBacks,
            favourite => favouriteService.SetFavouriteAsync(track.SourceId, track.Id, favourite));

        return row;
    }

    // Persists each change the user makes to one of the row's values after it was loaded.
    private void WriteBack<T>(
        TrackViewModel row, System.Linq.Expressions.Expression<Func<TrackViewModel, T>> value, string operation,
        CompositeDisposable writeBacks, Func<T, Task> persist)
    {
        var command = ReactiveCommand.CreateFromTask(persist);
        command.ThrownExceptions.Subscribe(ex => logger.LogUiOperationFailed(operation, ex));
        writeBacks.Add(command);
        writeBacks.Add(row.WhenAnyValue(value).Skip(1).DistinctUntilChanged().InvokeCommand(command));
    }
}
