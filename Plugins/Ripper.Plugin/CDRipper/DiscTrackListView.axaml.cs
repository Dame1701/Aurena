// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;

namespace Ripper.Plugin.MainView;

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