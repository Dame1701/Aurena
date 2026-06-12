// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace AudioTransformation.Plugin.CdRipper;

internal partial class DiscTrackListView : ReactiveUserControl<RipperPluginViewModel>
{
    public DiscTrackListView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}