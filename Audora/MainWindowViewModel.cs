// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Audora.Controls;
using Audora.Controls.MediaPlugins;
using Audora.ViewModels.Editors;
using Avalonia.Controls;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Audora;

public class MainWindowViewModel : ReactiveObject
{
    public IEditorViewModel? SelectedEditor { get; private set; }
    
    public ObservableCollection<IEditorViewModel> AvailableEditors { get; init; }
    
    public ICommand ChangeEditorCommand { get; }
    
    public MainWindowViewModel(
        IConfiguration configuration,
        PlayerTransportViewModel playerTransportViewModel, 
        MediaPluginsViewModel mediaPluginsViewModel,
        IEnumerable<IEditorViewModel> editors)
    {
        AvailableEditors = SetupEditors(editors.ToList(), configuration["EditorTabOrder"]);
        SelectEditor(AvailableEditors.FirstOrDefault());
        
        ChangeEditorCommand = ReactiveCommand.Create<IEditorViewModel>(ChangeSelectedEditor);
        
        PlayerTransportViewModel = playerTransportViewModel;
        MediaPluginsViewModel = mediaPluginsViewModel;
    }
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; }

    private void ChangeSelectedEditor(IEditorViewModel editor)
    {
        SelectEditor(editor);
        this.RaisePropertyChanged(nameof(SelectedEditor));
    }
    
    public MediaPluginsViewModel MediaPluginsViewModel { get; }
    
    private ObservableCollection<IEditorViewModel> SetupEditors(List<IEditorViewModel> editors, string? editorTabOrder)
    {
        var sortedEditors = new ObservableCollection<IEditorViewModel>();
        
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

    private void SelectEditor(IEditorViewModel? selectedEditor)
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