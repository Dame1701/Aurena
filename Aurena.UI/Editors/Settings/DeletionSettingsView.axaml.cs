// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Aurena.UI.Editors.Settings;

// The delete-to-Trash toggle, shown inside the Library editor's pinned panel. A plain bound view — no
// window-level work — so the code-behind is just the XAML loader.
internal partial class DeletionSettingsView : UserControl
{
    public DeletionSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}