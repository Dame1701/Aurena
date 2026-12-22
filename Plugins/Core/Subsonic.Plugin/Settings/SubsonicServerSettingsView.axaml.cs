// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Subsonic.Plugin;

internal partial class SubsonicServerSettingsView : ReactiveUserControl<SubsonicSettingsViewModel>
{
    public SubsonicServerSettingsView()
    {
        InitializeComponent();
    }
}