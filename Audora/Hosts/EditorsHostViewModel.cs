// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.UI.Editors;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Audora;

public class EditorsHostViewModel : ReactiveObject
{
    public EditorsHostViewModel(
        IConfiguration configuration,
        IEnumerable<EditorViewModel> editors)
    {
        AvailableEditors = SetupEditors(editors.ToList(), configuration["EditorTabOrder"]);
        SelectEditor(AvailableEditors.FirstOrDefault());

        ChangeEditorCommand = ReactiveCommand.Create<EditorViewModel>(ChangeSelectedEditor);
    }

    public EditorViewModel? SelectedEditor { get; private set; }

    public double SelectedEditorMinWidth => SelectedEditor?.MinWidth ?? 0;

    public ObservableCollection<EditorViewModel> AvailableEditors { get; init; }

    public ICommand ChangeEditorCommand { get; }

    private void ChangeSelectedEditor(EditorViewModel editor)
    {
        SelectEditor(editor);
        this.RaisePropertyChanged(nameof(SelectedEditor));
        this.RaisePropertyChanged(nameof(SelectedEditorMinWidth));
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