// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.UI;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Search;

// A collection hit row: name + subsong count. SelectCommand opens the collection (handled by the
// results VM, which owns the hydrate path).
internal sealed class RetroCollectionSearchResultViewModel : ViewModelBase
{
    public RetroCollectionSearchResultViewModel(RetroCollectionSummary summary)
    {
        Summary = summary;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroCollectionSummary Summary { get; }
    public string Name => RetroCollectionNaming.DisplayName(Summary.CustomName, Summary.Name);

    // The pool-relative directory (e.g. "CPC/Games"), shown as a subtitle so same-named collections in
    // different folders are tellable apart. Empty for a collection at the pool root, where the name
    // already is the pool name.
    public string RelativePath => RetroCollectionNaming.CleanAutoName(Summary.DirectoryPath);
    public bool HasRelativePath => !string.IsNullOrEmpty(Summary.DirectoryPath);

    public string TrackCountLabel =>
        $"{Summary.TrackCount} subsong{(Summary.TrackCount == 1 ? string.Empty : "s")}";

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}

// A subsong hit row: subsong name + owning collection + duration. SelectCommand opens the collection
// focused on this subsong.
internal sealed class RetroTrackSearchResultViewModel : ViewModelBase
{
    public RetroTrackSearchResultViewModel(RetroTrackSnapshot track, RetroCollectionSummary collection)
    {
        Track = track;
        Collection = collection;
        // The file name is what was matched and what the user recognises; a user-edited CustomName wins.
        // A file's subsongs all share that name, so the subsong number (1-based) disambiguates the rows.
        TrackName = $"{track.CustomName ?? track.DisplayFileName} ({track.SubsongIndex + 1})";
        // The location line shows the collection's pool-relative path (e.g. "CPC/Games") so same-named
        // folders are tellable apart, matching the collection result rows. A collection at the pool root
        // has no directory, so it falls back to its display name (the pool name, or a user CustomName).
        CollectionName = string.IsNullOrEmpty(collection.DirectoryPath)
            ? RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name)
            : RetroCollectionNaming.CleanAutoName(collection.DirectoryPath);
        Duration = track.Duration;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroTrackSnapshot Track { get; }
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