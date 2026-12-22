// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tools.MergeAlbum;

internal sealed class AlbumPickerItemViewModel : ViewModelBase
{
    private readonly AlbumPickerViewModel _owner;

    public AlbumPickerItemViewModel(AlbumPickerItem item, AlbumPickerViewModel owner)
    {
        Item = item;
        _owner = owner;
        SelectCommand = ReactiveCommand.Create(() => _owner.Select(this));
    }

    public AlbumPickerItem Item { get; }
    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
    public bool IsSelected => _owner.IsSelectedId(Item.Id);
    public bool IsDisabled => !IsSelected && _owner.IsAtLimit;
    public double ItemOpacity => IsDisabled ? 0.4 : 1.0;
    public string? DisabledTooltip => IsDisabled ? $"Maximum of {_owner.MaxSelections} albums reached" : null;

    internal void NotifySelectionChanged()
    {
        this.RaisePropertyChanged(nameof(IsSelected));
        this.RaisePropertyChanged(nameof(IsDisabled));
        this.RaisePropertyChanged(nameof(ItemOpacity));
        this.RaisePropertyChanged(nameof(DisabledTooltip));
    }
}