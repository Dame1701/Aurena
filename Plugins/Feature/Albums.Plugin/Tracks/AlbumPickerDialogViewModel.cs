// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using System.Reactive;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class AlbumPickerDialogViewModel : ViewModelBase
{
    private ReleaseCandidateItemViewModel? _selectedRelease;

    public AlbumPickerDialogViewModel(
        IReadOnlyList<ReleaseCandidate> releases,
        string currentName, string currentArtist, string currentYear)
    {
        var keepCurrent = new ReleaseCandidateItemViewModel(
            $"{currentName} ({currentYear}) — {currentArtist}  [keep current]");

        Releases = new[]
            {
                keepCurrent
            }
            .Concat(releases.Select(r => new ReleaseCandidateItemViewModel(r)))
            .ToList();

        _selectedRelease = keepCurrent;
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