// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
