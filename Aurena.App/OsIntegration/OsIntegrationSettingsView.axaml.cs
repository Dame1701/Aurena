// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Aurena.OsIntegration;

// The three desktop-integration switches. A plain bound view — no window-level work — so the code-behind is
// just the XAML loader.
internal partial class OsIntegrationSettingsView : UserControl
{
    public OsIntegrationSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}
