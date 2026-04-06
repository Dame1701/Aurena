// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;
using Ripper.Plugin.TrackSplitter.UI;

namespace Ripper.Plugin.TrackSplitter;

public partial class TrackSegmentListView : ReactiveUserControl<TrackSplitterViewModel>
{
    public TrackSegmentListView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}