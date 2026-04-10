// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Input;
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

    private void NameBox_DoubleTapped(object? sender, TappedEventArgs e)
    {
        ViewModel?.SuggestNameCommand.Execute(null);
        e.Handled = true;
    }
}