// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Markup.Xaml;
using ReactiveUI.Avalonia;

namespace Aurena.Hosts.Workflows;

internal partial class WorkflowsSettingsView : ReactiveUserControl<WorkflowsSettingsViewModel>
{
    public WorkflowsSettingsView()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}