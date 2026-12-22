// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace AudioTransformation.Plugin.Encoding;

internal partial class EncodingProfilesEditorView : ReactiveUserControl<EncodingProfilesEditorViewModel>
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