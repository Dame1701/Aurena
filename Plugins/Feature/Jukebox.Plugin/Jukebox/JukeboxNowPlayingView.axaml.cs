// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Reactive;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Jukebox.Plugin.Jukebox;

internal partial class JukeboxNowPlayingView : ReactiveUserControl<JukeboxPluginViewModel>
{
    private CancellationTokenSource? _fadeCts;

    public JukeboxNowPlayingView()
    {
        InitializeComponent();
        this.WhenActivated(disposables =>
        {
            ViewModel!.WhenAnyValue(x => x.ArtworkBitmap)
                .Subscribe(CrossFadeArtwork)
                .DisposeWith(disposables);

            Disposable.Create(() =>
            {
                _fadeCts?.Cancel();
                _fadeCts?.Dispose();
                _fadeCts = null;
            }).DisposeWith(disposables);
        });
    }

    private void CrossFadeArtwork(Bitmap? bitmap)
    {
        // Null the field straight after disposing so it never holds a disposed CTS. Otherwise the
        // null-bitmap branch (e.g. when the queue is cleared) would dispose it but leave the field
        // dangling, and the deactivation handler's _fadeCts?.Cancel() on tab-change would throw
        // ObjectDisposedException. Invariant: _fadeCts is non-null only while a live fade is running.
        _fadeCts?.Cancel();
        _fadeCts?.Dispose();
        _fadeCts = null;

        if (bitmap is null)
        {
            ArtworkBack.Source = null;
            ArtworkFront.Source = null;
            ArtworkFront.Opacity = 0;
            return;
        }

        _fadeCts = new CancellationTokenSource();
        _ = RunFadeAsync(bitmap, _fadeCts.Token);
    }

    private async Task RunFadeAsync(Bitmap? bitmap, CancellationToken ct)
    {
        try
        {
            ArtworkFront.Source = bitmap;
            ArtworkFront.Opacity = 0;

            var animation = new Animation
            {
                Duration = TimeSpan.FromMilliseconds(400),
                FillMode = FillMode.Forward,
                Easing = new CubicEaseInOut(),
                Children =
                {
                    new KeyFrame
                    {
                        Cue = new Cue(0d),
                        Setters =
                        {
                            new Setter(OpacityProperty, 0d)
                        }
                    },
                    new KeyFrame
                    {
                        Cue = new Cue(1d),
                        Setters =
                        {
                            new Setter(OpacityProperty, 1d)
                        }
                    }
                }
            };

            await animation.RunAsync(ArtworkFront, ct);

            if (!ct.IsCancellationRequested)
            {
                ArtworkBack.Source = bitmap;
                ArtworkFront.Opacity = 0;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}