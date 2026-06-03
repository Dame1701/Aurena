// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.Core;
using Audora.UI.Reactive;
using Avalonia.Input;
using Avalonia.Media;
using Material.Icons;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Audora.UI.Common;

public partial class PlayerTransportView : ReactiveUserControl<PlayerTransportViewModel>
{
    private bool _activeIsA = true;
    private bool _isDragging;
    private double _pendingSeekPosition;

    public PlayerTransportView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.ViewModel)
                .WhereNotNull()
                .Do(vm => PlayPauseIconA.Kind = IconKindFor(vm.State))
                .SelectMany(vm => vm.WhenAnyValue(v => v.State).Skip(1))
                .Subscribe(CrossTransition)
                .DisposeWith(disposables);

            PositionSlider.AddHandler(PointerPressedEvent, OnSliderPointerPressed, handledEventsToo: true);
            PositionSlider.AddHandler(PointerReleasedEvent, OnSliderPointerReleased, handledEventsToo: true);
            PositionSlider.AddHandler(PointerMovedEvent, OnSliderPointerMoved, handledEventsToo: true);

            Disposable.Create(() =>
            {
                PositionSlider.RemoveHandler(PointerPressedEvent, OnSliderPointerPressed);
                PositionSlider.RemoveHandler(PointerReleasedEvent, OnSliderPointerReleased);
                PositionSlider.RemoveHandler(PointerMovedEvent, OnSliderPointerMoved);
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
            PlayerState.Paused => MaterialIconKind.Play,
            PlayerState.NoMedia => MaterialIconKind.MusicOff,
            _ => MaterialIconKind.Play
        };
    }

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isDragging = true;
        ViewModel?.PauseSmoothUpdates(true);
    }

    private void OnSliderPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isDragging)
        {
            _pendingSeekPosition = PositionSlider.Value;
        }
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;

            if (ViewModel is not null)
            {
                ViewModel.Position = (float)PositionSlider.Value;
                ViewModel.PauseSmoothUpdates(false);
            }
        }
    }
}