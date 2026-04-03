// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Interactivity;
using AvaWindow = Avalonia.Controls.Window;

namespace Ripper.Plugin.TrackSplitter.UI;

public partial class TrackSplitterWindow : AvaWindow
{
    public TrackSplitterWindow()
    {
        InitializeComponent();
    }

    public TrackSplitterWindow(TrackSplitterViewModel viewModel) : this()
    {
        DataContext = viewModel;

        viewModel.OpenWindowRequested += () =>
        {
            if (!IsVisible)
            {
                Show();
            }
            else
            {
                Activate();
            }
        };
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        Hide();
    }
}
