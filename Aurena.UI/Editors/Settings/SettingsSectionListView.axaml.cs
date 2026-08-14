// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Aurena.UI.Editors;

// One view shared by every category-only settings editor (Servers & Sharing, AI, General). It binds the base
// SettingsSectionEditorViewModel, so the same template serves each concrete editor — the DataTemplate
// registration maps each concrete view-model type to a fresh instance of this control.
public partial class SettingsSectionListView : ReactiveUserControl<SettingsSectionEditorViewModel>
{
    public SettingsSectionListView()
    {
        InitializeComponent();
    }
}
