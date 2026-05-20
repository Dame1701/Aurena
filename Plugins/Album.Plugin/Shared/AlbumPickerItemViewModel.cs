// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using ReactiveUI;

namespace Album.Plugin.Shared;

public sealed class AlbumPickerItemViewModel : ReactiveObject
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
    public bool IsSelected => _owner.SelectedResult?.Id == Item.Id;

    internal void NotifySelectionChanged()
    {
        this.RaisePropertyChanged(nameof(IsSelected));
    }
}