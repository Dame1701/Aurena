// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Audora.Controls.Editors;
using Audora.ViewModels.Editors;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Audora;

public partial class MainWindowView : Window
{
    public MainWindowView()
    {
        InitializeComponent();
        RegisterDataTemplates();
    }
    
    private void RegisterDataTemplates()
    {
        RegisterTemplate(typeof(SettingsEditorViewModel), typeof(SettingsEditorView));
        RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView));
    }
    
    private void RegisterTemplate(Type viewModelType, Type viewType)
    {
        var template = new FuncDataTemplate(viewModelType, (vm, scope) =>
        {
            if (Activator.CreateInstance(viewType) is not Control view)
            {
                throw new Exception($"View: {viewType.FullName} should not be null");
            }
            
            view.DataContext = vm;
            return view;
        });
    
        DataTemplates.Add(template);
    }
}