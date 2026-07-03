// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Reactive.Linq;
using ReactiveUI;

namespace Album.Plugin.Tools.MergeAlbum;

internal sealed class MergeSectionHeaderViewModel : ViewModelBase
{
    public MergeSectionHeaderViewModel(string label, IReadOnlyList<MergeTrackViewModel> tracks)
    {
        Label = label;
        var tracks1 = tracks;

        var first = tracks.FirstOrDefault()?.DiscNumber;
        BulkDiscNumber = tracks.Count > 0 && tracks.All(t => t.DiscNumber == first)
            ? first
            : null;

        this.WhenAnyValue(x => x.BulkDiscNumber)
            .Skip(1)
            .Where(v => v is not null)
            .Subscribe(value =>
            {
                foreach (var track in tracks1)
                {
                    track.DiscNumber = value;
                }
            });
    }

    public string Label { get; }

    public decimal? BulkDiscNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}