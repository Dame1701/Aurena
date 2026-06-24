// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.Core.TypedIds;
using Aurena.UI;
using ReactiveUI;

namespace Podcast.Plugin.Podcasts;

internal sealed class ChangeMediaPoolDialogViewModel : ReactiveObject
{
    public ChangeMediaPoolDialogViewModel(IReadOnlyList<MediaPoolItem> pools, MediaPoolId? current)
    {
        Pools = pools;
        SelectedPool = (current is { } id ? pools.FirstOrDefault(p => p.Id == id) : null) ?? pools.FirstOrDefault();
        ConfirmCommand = ReactiveCommand.Create(() => { });
        CancelCommand = ReactiveCommand.Create(() => { });
    }

    public IReadOnlyList<MediaPoolItem> Pools { get; }

    public MediaPoolItem? SelectedPool
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public MediaPoolId? SelectedPoolId => SelectedPool?.Id;

    public ReactiveCommand<Unit, Unit> ConfirmCommand { get; }

    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
}