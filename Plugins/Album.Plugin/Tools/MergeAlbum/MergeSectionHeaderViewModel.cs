// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using ReactiveUI;

namespace Album.Plugin.Tools.MergeAlbum;

public sealed class MergeSectionHeaderViewModel : ReactiveObject
{
    private readonly IReadOnlyList<MergeTrackViewModel> _tracks;

    public MergeSectionHeaderViewModel(string label, IReadOnlyList<MergeTrackViewModel> tracks)
    {
        Label = label;
        _tracks = tracks;

        var first = tracks.FirstOrDefault()?.DiscNumber;
        BulkDiscNumber = tracks.Count > 0 && tracks.All(t => t.DiscNumber == first)
            ? first
            : null;

        this.WhenAnyValue(x => x.BulkDiscNumber)
            .Skip(1)
            .Where(v => v is not null)
            .Subscribe(value =>
            {
                foreach (var track in _tracks)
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
