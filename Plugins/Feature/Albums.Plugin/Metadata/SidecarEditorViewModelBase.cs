// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Metadata;

// What the album and track sidecar editors share: a list of field rows to compare and edit, Save and Back,
// and the "leave without saving?" question when the user backs out of edits. A subclass says which rows it
// has and how a saved set of rows becomes its sidecar; it knows nothing of the view models around it.
internal abstract class SidecarEditorViewModelBase : ViewModelBase
{
    private readonly IEditorDialogs _dialogs;
    private readonly Action _navigateBack;

    protected SidecarEditorViewModelBase(
        IReadOnlyList<SidecarFieldRowViewModel> fields, Action navigateBack, IEditorDialogs dialogs)
    {
        Fields = fields;
        _navigateBack = navigateBack;
        _dialogs = dialogs;

        fields.Select(f => f.WhenAnyValue(x => x.ProposedValue))
            .Merge()
            .Subscribe(_ => this.RaisePropertyChanged(nameof(HasChanges)));

        SaveCommand = ReactiveCommand.Create(() =>
        {
            Save();
            _navigateBack();
        });
        BackCommand = ReactiveCommand.CreateFromTask(GoBackAsync);
    }

    public IReadOnlyList<SidecarFieldRowViewModel> Fields { get; }

    public ICommand SaveCommand { get; }
    public ICommand BackCommand { get; }

    public bool HasChanges => Fields.Any(f => f.ProposedValue != f.CurrentValue);

    private bool HasEdits => Fields.Any(f => f.IsDirty);

    // Hands the edited rows to whoever opened the editor; the base then navigates back.
    protected abstract void Save();

    protected string GetField(string name)
        => Fields.FirstOrDefault(f => f.FieldName == name)?.ProposedValue ?? string.Empty;

    protected static string GenresToString(IEnumerable<string>? genres)
        => genres is null ? string.Empty : string.Join(", ", genres);

    protected static List<string> ParseGenres(string value)
        => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    private async Task GoBackAsync()
    {
        if (HasEdits && !await _dialogs.ConfirmLeaveAsync())
        {
            return;
        }

        _navigateBack();
    }
}
