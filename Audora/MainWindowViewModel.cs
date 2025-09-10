// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Windows.Input;
using Audora.Controls;
using Audora.Controls.Editors;
using Audora.Controls.MediaPlugins;
using Audora.ViewModels.Editors;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora;

public class MainWindowViewModel : ReactiveObject
{
    private readonly Dictionary<Editor, IEditorViewModel> _availableEditors = new();
    
    private Editor _selectedEditor;
    
    public ICommand ChangeEditorCommand { get; }
    
    public Editor SelectedEditor
    {
        get => _selectedEditor;
        set
        {
            _selectedEditor = value;
            this.RaisePropertyChanged(nameof(SelectedEditorView));
        }
    }
    
    public MainWindowViewModel(
        PlayerTransportViewModel playerTransportViewModel, 
        MediaPluginsViewModel mediaPluginsViewModel,
        IEnumerable<IEditorViewModel> editors)
    {
        ChangeEditorCommand = ReactiveCommand.Create<Editor>(ChangeSelectedEditor);
        
        PlayerTransportViewModel = playerTransportViewModel;
        MediaPluginsViewModel = mediaPluginsViewModel;
        
        foreach (var editor in editors)
        {
            _availableEditors.Add(editor.EditorType, editor);
        }

        _selectedEditor = Editor.Playlists;
    }
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; }

    public UserControl SelectedEditorView => _availableEditors[_selectedEditor].View;

    public MediaPluginsViewModel MediaPluginsViewModel { get; }
    
    private void ChangeSelectedEditor(Editor editor)
    {
        SelectedEditor = editor;
    }
}