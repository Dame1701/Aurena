// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tools.MergeAlbum;

internal sealed class MergeAlbumViewModel : ViewModelBase
{
    private readonly MergePlan _plan;

    public MergeAlbumViewModel(MergePlan plan)
    {
        _plan = plan;
        AlbumName = plan.AlbumName;
        Artist = plan.Artist;
        Year = plan.Year;

        foreach (var item in plan.Items)
        {
            Tracks.Add(item);
        }

        var targetTracks = Tracks.OfType<MergeTrackViewModel>().Where(t => !t.IsFromSource).ToList();

        if (targetTracks.Count > 0)
        {
            targetTracks.Select(t => t.WhenAnyValue(x => x.FileName).Skip(1).Select(_ => Unit.Default))
                .Merge()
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
    }

    public string Artist
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Year
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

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

    // The merge as the user has edited it, read on the UI thread so the copy never touches this view-model.
    // A track or disc number the user left blank or negative is written as 0 (disc: as 1 when blank).
    public MergeRequest ToRequest()
        => new(
            _plan.SourceDirectory,
            _plan.AdditionalDirectories,
            AlbumName,
            Artist,
            Year,
            Tracks.OfType<MergeTrackViewModel>().Select(t => t.ToPlan()).ToList());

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

            if (_plan.SourceExistingFileNames.Contains(track.FileName))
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
        CanConfirm = !string.IsNullOrWhiteSpace(AlbumName) &&
                     !string.IsNullOrWhiteSpace(Artist) &&
                     Tracks.OfType<MergeTrackViewModel>()
                         .All(t => t is { HasConflict: false, HasInvalidFileName: false });
    }
}