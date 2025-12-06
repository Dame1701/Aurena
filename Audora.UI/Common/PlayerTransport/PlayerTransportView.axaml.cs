// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.UI.Common;

public partial class PlayerTransportView : UserControl
{
    private bool _isDragging;
    private double _pendingSeekPosition;

    public PlayerTransportView()
    {
        InitializeComponent();

        // Hook up pointer events to the slider
        PositionSlider.AddHandler(PointerPressedEvent, OnSliderPointerPressed, handledEventsToo: true);
        PositionSlider.AddHandler(PointerReleasedEvent, OnSliderPointerReleased, handledEventsToo: true);
        PositionSlider.AddHandler(PointerMovedEvent, OnSliderPointerMoved, handledEventsToo: true);
    }

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // User started dragging
        _isDragging = true;

        // Pause smooth position updates while dragging
        if (DataContext is PlayerTransportViewModel viewModel)
        {
            viewModel.PauseSmoothUpdates(true);
        }
    }

    private void OnSliderPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isDragging)
        {
            // Store the current slider value while dragging (visual feedback only)
            _pendingSeekPosition = PositionSlider.Value;
        }
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;

            // Resume smooth position updates
            if (DataContext is PlayerTransportViewModel viewModel)
            {
                // First perform the seek with the final position
                viewModel.Position = (float)PositionSlider.Value;

                // Then resume smooth updates
                viewModel.PauseSmoothUpdates(false);
            }
        }
    }
}