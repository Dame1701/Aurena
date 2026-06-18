// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI.Avalonia;

namespace Album.Plugin.MediaScan;

internal partial class MediaScanView : ReactiveUserControl<MediaScanViewModel>
{
    // Auto-scroll to the newest found item lives in the shared MediaScanPanel, so this view is just
    // its template wiring.
    public MediaScanView()
    {
        InitializeComponent();
    }
}
