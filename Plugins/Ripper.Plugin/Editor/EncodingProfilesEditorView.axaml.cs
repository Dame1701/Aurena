// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Ripper.Plugin.Editor;

public partial class EncodingProfilesEditorView : UserControl
{
    public EncodingProfilesEditorView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
