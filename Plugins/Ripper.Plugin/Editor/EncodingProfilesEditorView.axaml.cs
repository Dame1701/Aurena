// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;

namespace Ripper.Plugin.Editor;

public partial class EncodingProfilesEditorView : ReactiveUserControl<EncodingProfilesEditorViewModel>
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
