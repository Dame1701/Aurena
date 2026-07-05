// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.UI;
using ReactiveUI;

namespace Album.Plugin.Metadata;

internal class SidecarFieldRowViewModel : ViewModelBase
{
    private readonly string _initialProposedValue;

    public SidecarFieldRowViewModel(string fieldName, string displayName, string? currentValue,
        string? proposedValue, bool isReadOnly = false)
    {
        FieldName = fieldName;
        DisplayName = displayName;
        CurrentValue = currentValue ?? string.Empty;
        IsReadOnly = isReadOnly;
        _initialProposedValue = proposedValue ?? string.Empty;
        ProposedValue = _initialProposedValue;
        var canCopy = this.WhenAnyValue(x => x.ProposedValue, v => v != CurrentValue);
        CopyCurrentToProposedCommand = ReactiveCommand.Create(() => ProposedValue = CurrentValue, canCopy);
    }

    public string FieldName { get; }
    public string DisplayName { get; }
    public string CurrentValue { get; }
    public bool IsReadOnly { get; }

    public string ProposedValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDirty => ProposedValue != _initialProposedValue;

    public ICommand CopyCurrentToProposedCommand { get; }
}