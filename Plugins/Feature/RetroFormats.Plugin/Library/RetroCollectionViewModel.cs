// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Reactive;
using Aurena.Core.TypedIds;
using ReactiveUI;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroCollectionViewModel : ViewModelBase
{
    public RetroCollectionViewModel(RetroCollectionSummary summary)
    {
        Summary = summary;
        SelectCommand = ReactiveCommand.Create(() => { });
    }

    public RetroCollectionSummary Summary { get; }
    public RetroCollectionId Id => Summary.Id;
    public string Name => RetroCollectionNaming.DisplayName(Summary.CustomName, Summary.Name);
    public int TrackCount => Summary.TrackCount;
    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}