// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
