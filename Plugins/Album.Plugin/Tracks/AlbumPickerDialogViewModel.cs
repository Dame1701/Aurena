// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Album.Plugin.Data.Models;
using ReactiveUI;

namespace Album.Plugin.Tracks;

internal class AlbumPickerDialogViewModel : ReactiveObject
{
    private ReleaseCandidateItemViewModel? _selectedRelease;

    public AlbumPickerDialogViewModel(IReadOnlyList<ReleaseCandidate> releases)
    {
        Releases = releases.Select(r => new ReleaseCandidateItemViewModel(r)).ToList();
        _selectedRelease = Releases.FirstOrDefault();
        ConfirmCommand = ReactiveCommand.Create(() => { });
        CancelCommand = ReactiveCommand.Create(() => { });
    }

    public IReadOnlyList<ReleaseCandidateItemViewModel> Releases { get; }

    public ReleaseCandidateItemViewModel? SelectedRelease
    {
        get => _selectedRelease;
        set => this.RaiseAndSetIfChanged(ref _selectedRelease, value);
    }

    public ReleaseCandidate? SelectedCandidate => SelectedRelease?.Candidate;

    public ReactiveCommand<Unit, Unit> ConfirmCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
}
