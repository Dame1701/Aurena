// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Audora;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // Fade in
        await AnimateOpacityAsync(0, 1, TimeSpan.FromMilliseconds(500));

        // Wait (simulate load time)
        //await Task.Delay(2000);

        // Fade out
       // await AnimateOpacityAsync(1, 0, TimeSpan.FromMilliseconds(500));

       // Close();
    }

    private Task AnimateOpacityAsync(double from, double to, TimeSpan duration)
    {
        var tcs = new TaskCompletionSource();

        var anim = new Animation
        {
            Duration = duration,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(OpacityProperty, from) }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(OpacityProperty, to) }
                }
            }
        };

        anim.RunAsync(this, CancellationToken.None).ContinueWith(_ => tcs.SetResult());
        return tcs.Task;
    }
}
