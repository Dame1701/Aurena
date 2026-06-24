// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core.SmartPlaylists;
using ReactiveUI;

namespace Playlists.Plugin.SmartPlaylists;

// One ordering level in the Sorting section: a property and a direction.
internal sealed class SortRowViewModel : ReactiveObject
{
    private bool _descending;

    public SortRowViewModel(
        IReadOnlyList<PropertyDescriptor> properties, Action<SortRowViewModel> remove, SortDefinition? initial = null)
    {
        Properties = properties;
        SelectedProperty = initial is null ? properties[0] : properties.First(p => p.Property == initial.Property);
        _descending = initial?.Descending ?? true;
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }

    public IReadOnlyList<PropertyDescriptor> Properties { get; }

    public ICommand RemoveCommand { get; }

    public PropertyDescriptor SelectedProperty
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // True = descending (the common case for "most/highest/newest first"). Ascending is the mirror, so
    // the two segmented direction buttons bind to one each and stay mutually exclusive.
    public bool Descending
    {
        get => _descending;
        set
        {
            this.RaiseAndSetIfChanged(ref _descending, value);
            this.RaisePropertyChanged(nameof(Ascending));
        }
    }

    public bool Ascending
    {
        get => !_descending;
        set => Descending = !value;
    }

    public SortDefinition ToSort()
    {
        return new SortDefinition(SelectedProperty.Property, Descending);
    }
}