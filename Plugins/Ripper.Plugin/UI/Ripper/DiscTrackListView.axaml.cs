// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace Ripper.Plugin.UI.Ripper;

public partial class DiscTrackListView : ReactiveUserControl<RipperPluginViewModel>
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