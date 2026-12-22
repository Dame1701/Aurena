// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.UI.Reactive;
using Aurena.UI.Threading;
using Avalonia;
using Avalonia.Media;
using Material.Icons;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Common;

public partial class PlayerTransportView : ReactiveUserControl<PlayerTransportViewModel>
{
    private readonly FrameTicker _ticker;
    private bool _activeIsA = true;

    public PlayerTransportView()
    {
        InitializeComponent();

        // The smooth position bar is advanced by the compositor's frame clock rather than a 60 fps
        // dispatcher timer. A timer's ticks bear no relation to the frame about to be drawn, so they alias
        // against the refresh rate and, under load, queue up behind other UI work instead of coalescing —
        // which is what made the bar visibly jerk. One tick per rendered frame cannot do either.
        _ticker = FrameTicker.ForVisual(this, _ => ViewModel?.Tick(), "transport smooth position");

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.ViewModel)
                .WhereNotNull()
                .Do(vm => PlayPauseIconA.Kind = IconKindFor(vm.State))
                .SelectMany(vm => vm.WhenAnyValue(v => v.State).Skip(1))
                .Subscribe(CrossTransition)
                .DisposeWith(disposables);

            // Follow the bar's position for discrete moves too (a seek, a track change), which land while
            // the frame loop is stopped.
            this.WhenAnyValue(x => x.ViewModel)
                .WhereNotNull()
                .SelectMany(vm => vm.WhenAnyValue(v => v.Position).Select(_ => vm))
                .Subscribe(vm => PositionBar.Fraction = vm.PositionFraction)
                .DisposeWith(disposables);

            // Requesting animation frames keeps the compositor rendering, so only ask while the bar is
            // actually advancing — a paused or idle player must let the window settle.
            this.WhenAnyValue(x => x.ViewModel)
                .WhereNotNull()
                .SelectMany(vm => vm.WhenAnyValue(v => v.SmoothUpdatesActive))
                .Subscribe(active =>
                {
                    if (active)
                    {
                        _ticker.Start();
                        _ticker.EnsureRequested();
                    }
                    else
                    {
                        _ticker.Stop();
                    }
                })
                .DisposeWith(disposables);

            PositionBar.ScrubStarted += OnScrubStarted;
            PositionBar.ScrubCompleted += OnScrubCompleted;

            Disposable.Create(() =>
            {
                PositionBar.ScrubStarted -= OnScrubStarted;
                PositionBar.ScrubCompleted -= OnScrubCompleted;
                _ticker.Stop();
            }).DisposeWith(disposables);
        });
    }

    private void CrossTransition(PlayerState newState)
    {
        var incoming = _activeIsA ? PlayPauseIconB : PlayPauseIconA;
        var outgoing = _activeIsA ? PlayPauseIconA : PlayPauseIconB;

        incoming.Kind = IconKindFor(newState);

        if (incoming.RenderTransform is ScaleTransform inScale)
        {
            inScale.ScaleX = 1;
            inScale.ScaleY = 1;
        }

        incoming.Opacity = 1;

        if (outgoing.RenderTransform is ScaleTransform outScale)
        {
            outScale.ScaleX = 0;
            outScale.ScaleY = 0;
        }

        outgoing.Opacity = 0;

        _activeIsA = !_activeIsA;
    }

    private static MaterialIconKind IconKindFor(PlayerState state)
    {
        return state switch
        {
            PlayerState.Playing => MaterialIconKind.Pause,
            _ => MaterialIconKind.Play
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ticker.EnsureRequested();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _ticker.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnScrubStarted(object? sender, EventArgs e)
        => ViewModel?.PauseSmoothUpdates(true);

    private void OnScrubCompleted(object? sender, double fraction)
    {
        if (ViewModel is null)
        {
            return;
        }

        ViewModel.Position = (float)(fraction * 100.0);
        ViewModel.PauseSmoothUpdates(false);
    }
}