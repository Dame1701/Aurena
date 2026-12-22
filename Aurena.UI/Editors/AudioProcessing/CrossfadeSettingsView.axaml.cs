// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Aurena.UI.Editors;

internal partial class CrossfadeSettingsView : ReactiveUserControl<AudioProcessingEditorViewModel>
{
    public CrossfadeSettingsView()
    {
        InitializeComponent();
    }
}