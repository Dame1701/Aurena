// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;

namespace Ripper.Plugin.MainView;

public partial class RipperPluginView : ReactiveUserControl<RipperPluginViewModel>
{
    public RipperPluginView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
