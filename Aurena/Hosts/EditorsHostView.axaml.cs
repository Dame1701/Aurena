// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class EditorsHostView : ReactiveUserControl<EditorsHostViewModel>
{
    public EditorsHostView()
    {
        InitializeComponent();

        RegisterEditorDataTemplates();
    }

    private void RegisterEditorDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(SettingsEditorViewModel), typeof(SettingsEditorView));
        DataTemplates.RegisterTemplate(typeof(AudioProcessingEditorViewModel), typeof(AudioProcessingEditorView));
        DataTemplates.RegisterTemplate(typeof(MediaPoolsEditorViewModel), typeof(MediaPoolsEditorView));
        DataTemplates.RegisterTemplate(typeof(ThemesEditorViewModel), typeof(ThemesEditorView));
    }
}