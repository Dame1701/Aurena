// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class SplashWindow : ReactiveWindow<SplashWindowViewModel>
{
    public SplashWindow()
    {
        InitializeComponent();
        DataContext = new SplashWindowViewModel();
    }

    public async Task FadeOutAsync()
    {
        ViewModel!.Opacity = 0;
        await Task.Delay(500);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ViewModel!.Opacity = 1;
    }
}