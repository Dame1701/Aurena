// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Audora.Core;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.ReactiveUI;
using Material.Icons;

namespace Audora.UI.Common;

public partial class PlayerTransportView : ReactiveUserControl<PlayerTransportViewModel>
{
    private bool _activeIsA = true;
    private bool _isDragging;
    private double _pendingSeekPosition;
    private PlayerTransportViewModel? _viewModel;

    public PlayerTransportView()
    {
        InitializeComponent();

        PositionSlider.AddHandler(PointerPressedEvent, OnSliderPointerPressed, handledEventsToo: true);
        PositionSlider.AddHandler(PointerReleasedEvent, OnSliderPointerReleased, handledEventsToo: true);
        PositionSlider.AddHandler(PointerMovedEvent, OnSliderPointerMoved, handledEventsToo: true);

        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as PlayerTransportViewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            // Set initial icon on A with no animation
            PlayPauseIconA.Kind = IconKindFor(_viewModel.State);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerTransportViewModel.State) && _viewModel != null)
        {
            CrossTransition(_viewModel.State);
        }
    }

    private void CrossTransition(PlayerState newState)
    {
        var incoming = _activeIsA ? PlayPauseIconB : PlayPauseIconA;
        var outgoing = _activeIsA ? PlayPauseIconA : PlayPauseIconB;

        // Set the new icon on the hidden layer before revealing it
        incoming.Kind = IconKindFor(newState);

        // Incoming: scale up + fade in
        if (incoming.RenderTransform is ScaleTransform inScale)
        {
            inScale.ScaleX = 1;
            inScale.ScaleY = 1;
        }

        incoming.Opacity = 1;

        // Outgoing: scale down + fade out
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

        if (DataContext is PlayerTransportViewModel viewModel)
        {
            viewModel.PauseSmoothUpdates(true);
        }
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

            if (DataContext is PlayerTransportViewModel viewModel)
            {
                viewModel.Position = (float)PositionSlider.Value;
                viewModel.PauseSmoothUpdates(false);
            }
        }
    }
}