// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Search;

// A collection hit row: name + subsong count. SelectCommand opens the collection (handled by the
// results VM, which owns the hydrate path).
internal sealed class RetroCollectionSearchResultViewModel : ReactiveObject
{
    public RetroCollectionSearchResultViewModel(RetroCollectionSummary summary)
    {
        Summary = summary;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroCollectionSummary Summary { get; }
    public string Name => RetroCollectionNaming.DisplayName(Summary.CustomName, Summary.Name);

    public string TrackCountLabel =>
        $"{Summary.TrackCount} subsong{(Summary.TrackCount == 1 ? string.Empty : "s")}";

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}

// A subsong hit row: subsong name + owning collection + duration. SelectCommand opens the collection
// focused on this subsong.
internal sealed class RetroTrackSearchResultViewModel : ReactiveObject
{
    public RetroTrackSearchResultViewModel(RetroTrack track, RetroCollectionSummary collection)
    {
        Track = track;
        Collection = collection;
        // The file name is what was matched and what the user recognises; a user-edited CustomName wins.
        // A file's subsongs all share that name, so the subsong number (1-based) disambiguates the rows.
        TrackName = $"{track.CustomName ?? track.DisplayFileName} ({track.SubsongIndex + 1})";
        CollectionName = RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name);
        Duration = track.Duration;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroTrack Track { get; }
    public RetroCollectionSummary Collection { get; }
    public string TrackName { get; }
    public string CollectionName { get; }
    public TimeSpan Duration { get; }

    public string DurationFormatted => Duration == TimeSpan.Zero
        ? string.Empty
        : Duration.Hours > 0
            ? Duration.ToString(@"h\:mm\:ss")
            : Duration.ToString(@"m\:ss");

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}
