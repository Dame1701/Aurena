// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using ReactiveUI;

namespace Album.Plugin.Tracks;

public class SidecarFieldRowViewModel : ReactiveObject
{
    private readonly string _initialProposedValue;

    public SidecarFieldRowViewModel(string fieldName, string? currentValue, string? proposedValue)
    {
        FieldName = fieldName;
        CurrentValue = currentValue ?? string.Empty;
        _initialProposedValue = proposedValue ?? string.Empty;
        ProposedValue = _initialProposedValue;
        var canCopy = this.WhenAnyValue(x => x.ProposedValue, v => v != CurrentValue);
        CopyCurrentToProposedCommand = ReactiveCommand.Create(() => ProposedValue = CurrentValue, canCopy);
    }

    public string FieldName { get; }
    public string CurrentValue { get; }

    public string ProposedValue
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsDirty => ProposedValue != _initialProposedValue;

    public ICommand CopyCurrentToProposedCommand { get; }
}