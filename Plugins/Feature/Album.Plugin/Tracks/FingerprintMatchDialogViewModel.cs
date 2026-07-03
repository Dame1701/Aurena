// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Reactive;
using ReactiveUI;

namespace Album.Plugin.Tracks;

internal class FingerprintMatchDialogViewModel : ViewModelBase
{
    public FingerprintMatchDialogViewModel(IReadOnlyList<TrackReleaseChoiceViewModel> tracks)
    {
        Tracks = tracks;
        ConfirmCommand = ReactiveCommand.Create(() => { });
        CancelCommand = ReactiveCommand.Create(() => { });
    }

    public IReadOnlyList<TrackReleaseChoiceViewModel> Tracks { get; }
    public ReactiveCommand<Unit, Unit> ConfirmCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
}