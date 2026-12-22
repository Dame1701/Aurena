// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using ReactiveUI.Avalonia;

namespace Aurena.Hosts.Workflows;

// ReactiveUserControl (like the Scan tab) so the view's activation bridges to the view-model's activator.
internal partial class WorkflowsHubView : ReactiveUserControl<WorkflowsHubViewModel>
{
    public WorkflowsHubView()
    {
        InitializeComponent();
    }

    // The host swaps plugin views on tab change, so the view-model needs to know when its exit animations can
    // run: while attached a finished row waits for its slide-out; once detached it is archived immediately.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as WorkflowsHubViewModel)?.NotifyViewAttached();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        (DataContext as WorkflowsHubViewModel)?.NotifyViewDetached();
    }
}