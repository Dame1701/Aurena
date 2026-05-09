// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace Ripper.Plugin.UI.Ripper;

public partial class DiscView : ReactiveUserControl<RipperPluginViewModel>
{
    public DiscView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}