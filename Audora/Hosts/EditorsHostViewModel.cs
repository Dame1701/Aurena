// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.UI.Editors;
using Material.Icons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Audora;

public class EditorsHostViewModel : ReactiveObject
{
    public EditorsHostViewModel(
        IConfiguration configuration,
        IEnumerable<EditorViewModel> editors)
    {
        CollapseCommand = ReactiveCommand.Create(ToggleCollapsed);
        AvailableEditors = SetupEditors(editors.ToList(), configuration["EditorTabOrder"]);
        SelectEditor(AvailableEditors.FirstOrDefault());
    }

    public EditorViewModel? SelectedEditor { get; private set; }

    public double SelectedEditorMinWidth => SelectedEditor?.MinWidth ?? 0;

    public bool SelectedEditorResizable => SelectedEditor?.Resizable ?? false;

    public bool IsCollapsed { get; private set; }

    public MaterialIconKind CollapseIcon => IsCollapsed
        ? MaterialIconKind.UnfoldMoreVertical
        : MaterialIconKind.UnfoldLessVertical;

    public ObservableCollection<EditorViewModel> AvailableEditors { get; init; }

    public ICommand CollapseCommand { get; }

    private void ToggleCollapsed()
    {
        IsCollapsed = !IsCollapsed;
        this.RaisePropertyChanged(nameof(IsCollapsed));
        this.RaisePropertyChanged(nameof(CollapseIcon));
    }

    private void ChangeSelectedEditor(EditorViewModel editor)
    {
        SelectEditor(editor);
        this.RaisePropertyChanged(nameof(SelectedEditor));
        this.RaisePropertyChanged(nameof(SelectedEditorMinWidth));
        this.RaisePropertyChanged(nameof(SelectedEditorResizable));

        if (IsCollapsed)
        {
            IsCollapsed = false;
            this.RaisePropertyChanged(nameof(IsCollapsed));
            this.RaisePropertyChanged(nameof(CollapseIcon));
        }
    }

    private ObservableCollection<EditorViewModel> SetupEditors(List<EditorViewModel> editors, string? editorTabOrder)
    {
        var sortedEditors = new ObservableCollection<EditorViewModel>();

        if (editorTabOrder is not null)
        {
            foreach (var editorName in editorTabOrder.Split(','))
            {
                var editorToAdd = editors.FirstOrDefault(mp => mp.EditorName == editorName);
                if (editorToAdd is null)
                {
                    continue;
                }

                sortedEditors.Add(editorToAdd);
                editors.Remove(editorToAdd);
            }
        }

        foreach (var editor in editors)
        {
            sortedEditors.Add(editor);
        }

        foreach (var editor in sortedEditors)
        {
            var captured = editor;
            editor.SelectCommand = ReactiveCommand.Create(() => ChangeSelectedEditor(captured));
        }

        return sortedEditors;
    }

    private void SelectEditor(EditorViewModel? selectedEditor)
    {
        SelectedEditor = selectedEditor;

        if (selectedEditor is not null)
        {
            if (SelectedEditor is not null)
            {
                SelectedEditor.IsSelected = true;
            }
        }

        foreach (var editor in AvailableEditors)
        {
            if (!editor.Equals(selectedEditor))
            {
                editor.IsSelected = false;
            }
        }
    }
}