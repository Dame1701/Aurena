// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI.Avalonia;

namespace Aurena.Hosts.Scan;

// ReactiveUserControl (not a plain UserControl) so the view's activation bridges to the view-model's
// ViewModelActivator — that is what drives MediaPluginViewModel.InitialiseAsync, which loads the pool
// tabs when the Scan tab is shown.
internal partial class ScanHubView : ReactiveUserControl<ScanHubViewModel>
{
    public ScanHubView()
    {
        InitializeComponent();
    }
}