// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroCollectionViewModel : ReactiveObject
{
    public RetroCollectionViewModel(RetroCollection collection)
    {
        Collection = collection;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroCollection Collection { get; }
    public string Name => Collection.Name;
    public int TrackCount => Collection.Tracks.Count;
    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}