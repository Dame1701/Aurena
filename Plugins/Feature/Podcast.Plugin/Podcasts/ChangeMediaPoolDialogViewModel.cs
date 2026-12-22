// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.TypedIds;
using Aurena.UI;
using ReactiveUI;

namespace Podcast.Plugin.Podcasts;

internal sealed class ChangeMediaPoolDialogViewModel : ViewModelBase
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