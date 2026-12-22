// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Aurena.UI.Editors;

public partial class AudioProcessingEditorView : ReactiveUserControl<AudioProcessingEditorViewModel>
{
    public AudioProcessingEditorView()
    {
        InitializeComponent();
    }
}