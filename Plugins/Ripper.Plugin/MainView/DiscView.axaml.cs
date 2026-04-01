// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Ripper.Plugin.MainView;

public partial class DiscView : UserControl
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
