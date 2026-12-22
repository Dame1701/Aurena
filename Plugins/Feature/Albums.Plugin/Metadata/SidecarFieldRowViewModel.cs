// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Metadata;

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