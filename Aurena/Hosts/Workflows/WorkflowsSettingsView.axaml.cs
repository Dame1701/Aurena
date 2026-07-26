// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
