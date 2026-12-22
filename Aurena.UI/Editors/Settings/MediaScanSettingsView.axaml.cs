// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Aurena.UI.Editors.Settings;

internal partial class MediaScanSettingsView : UserControl
{
    public MediaScanSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}