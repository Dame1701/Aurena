// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Controls.Editors;
using Audora.Controls.Extensions;
using Audora.ViewModels.Editors;
using Avalonia.Controls;

namespace Audora;

public partial class MainWindowView : Window
{
    public MainWindowView()
    {
        InitializeComponent();
        
        RegisterEditorDataTemplates();
    }

    private void RegisterEditorDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(SettingsEditorViewModel), typeof(SettingsEditorView));
        DataTemplates.RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        DataTemplates.RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        DataTemplates.RegisterTemplate(typeof(PlaylistsEditorViewModel), typeof(PlaylistsEditorView));
    }
}