// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Aurena;

internal partial class MiniPlayerWindow : Window
{
    public MiniPlayerWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // Horizontally-resizable only. Avalonia has no per-axis resize lock, and SizeToContent only
        // sizes the window once (a manual drag even clears it), so once the content-fitted height has
        // settled we pin it (Min = Max) — the user can drag the width but the height stays put. The
        // feedback area is fixed-height + scrollable, so this pinned height never clips a long reply.
        Dispatcher.UIThread.Post(() =>
        {
            // Use the laid-out height (Bounds), not the Height property — Height is NaN while
            // SizeToContent is auto-managing it. Guard against a not-yet-measured (0) height.
            var height = Bounds.Height;
            if (height <= 0)
            {
                return;
            }

            SizeToContent = SizeToContent.Manual;
            MinHeight = height;
            MaxHeight = height;
        }, DispatcherPriority.Loaded);
    }

    // "Back to the full window": App owns the main/mini window swap, so defer to it rather than reaching
    // for the main window from here.
    private void OnRestoreClicked(object? sender, RoutedEventArgs e) =>
        (Application.Current as App)?.RestoreMainWindow();
}
