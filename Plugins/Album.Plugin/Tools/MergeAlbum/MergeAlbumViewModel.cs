// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using ReactiveUI;

namespace Album.Plugin.Tools.MergeAlbum;

public sealed class MergeAlbumViewModel : ReactiveObject
{
    private readonly HashSet<string> _sourceExistingFileNames;

    public MergeAlbumViewModel(
        string albumName,
        string artist,
        string year,
        IEnumerable<object> tracks,
        HashSet<string> sourceExistingFileNames)
    {
        AlbumName = albumName;
        Artist = artist;
        Year = year;
        _sourceExistingFileNames = sourceExistingFileNames;

        foreach (var item in tracks)
        {
            Tracks.Add(item);
        }

        var targetTracks = Tracks.OfType<MergeTrackViewModel>().Where(t => !t.IsFromSource).ToList();

        if (targetTracks.Count > 0)
        {
            Observable
                .Merge(targetTracks.Select(t => t.WhenAnyValue(x => x.FileName).Skip(1).Select(_ => Unit.Default)))
                .Subscribe(_ =>
                {
                    RevalidateConflicts();
                    UpdateCanConfirm();
                });
        }

        this.WhenAnyValue(x => x.AlbumName, x => x.Artist, (_, _) => Unit.Default)
            .Skip(1)
            .Subscribe(_ => UpdateCanConfirm());

        RevalidateConflicts();
        UpdateCanConfirm();

        ConfirmCommand = ReactiveCommand.Create(
            () => { },
            this.WhenAnyValue(x => x.CanConfirm, x => x.IsMerging, (can, merging) => can && !merging));

        CancelCommand = ReactiveCommand.Create(
            () => { },
            this.WhenAnyValue(x => x.IsMerging, m => !m));
    }

    public string AlbumName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Artist
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Year
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool CanConfirm
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsMerging
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double MergeProgress
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string MergeStatusText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ObservableCollection<object> Tracks { get; } = [];

    public ReactiveCommand<Unit, Unit> ConfirmCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    public void StartMerge()
    {
        IsMerging = true;
        MergeStatusText = "Merging…";
    }

    public void UpdateProgress(int current, int total, string trackName)
    {
        MergeProgress = total > 0 ? (double)current / total * 100 : 0;
        MergeStatusText = $"Copying {current} of {total}: {trackName}";
    }

    private void RevalidateConflicts()
    {
        var targetTracks = Tracks.OfType<MergeTrackViewModel>().Where(t => !t.IsFromSource).ToList();

        foreach (var track in targetTracks)
        {
            var otherTargetNames = targetTracks
                .Where(t => t != track)
                .Select(t => t.FileName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (_sourceExistingFileNames.Contains(track.FileName, StringComparer.OrdinalIgnoreCase))
            {
                track.HasConflict = true;
                track.ConflictMessage = "Filename already exists in source album folder";
            }
            else if (otherTargetNames.Contains(track.FileName))
            {
                track.HasConflict = true;
                track.ConflictMessage = "Filename conflicts with another track being merged";
            }
            else
            {
                track.HasConflict = false;
                track.ConflictMessage = string.Empty;
            }
        }
    }

    private void UpdateCanConfirm()
    {
        CanConfirm =
            !string.IsNullOrWhiteSpace(AlbumName) &&
            !string.IsNullOrWhiteSpace(Artist) &&
            Tracks.OfType<MergeTrackViewModel>().All(t => !t.HasConflict && !t.HasInvalidFileName);
    }
}
