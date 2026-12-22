// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Aurena;

public partial class MediaPluginsHostView : ReactiveUserControl<MediaPluginsHostViewModel>
{
    public MediaPluginsHostView()
    {
        InitializeComponent();
    }

    // Focusing the (empty) search box opens the recent-searches flyout. Kept in code-behind because it's a
    // view-only focus concern; the view model owns whether there is anything to show.
    private void OnSearchBoxGotFocus(object? sender, RoutedEventArgs e) =>
        ViewModel?.GlobalSearch.NotifySearchBoxFocused();
}