// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class FingerprintMatchDialogViewModel(IReadOnlyList<TrackReleaseChoiceViewModel> tracks) : ViewModelBase
{

    public IReadOnlyList<TrackReleaseChoiceViewModel> Tracks { get; } = tracks;
    public ReactiveCommand<Unit, Unit> ConfirmCommand { get; } = ReactiveCommand.Create(() => { });
    public ReactiveCommand<Unit, Unit> CancelCommand { get; } = ReactiveCommand.Create(() => { });
}