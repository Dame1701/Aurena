// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.ViewModels;

public class MainWindowViewModel : ReactiveObject
{
    private readonly Dictionary<Editor, IEditorViewModel> _availableEditors = new();
    
    private Editor _selectedEditor;
    
    public MainWindowViewModel(
        PlayerTransportViewModel playerTransportViewModel, 
        MediaPluginsViewModel mediaPluginsViewModel,
        IEnumerable<IEditorViewModel> editors)
    {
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
}