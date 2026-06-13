// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Appliance;
using Aurena.UI.Common;
using ReactiveUI;

namespace Aurena;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    VuMeterViewModel vuMeterViewModel,
    MediaPluginsHostViewModel mediaPluginsHostViewModel,
    EditorsHostViewModel editorsHostViewModel,
    ApplianceControlsViewModel applianceControlsViewModel) : ReactiveObject
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;

    public VuMeterViewModel VuMeterViewModel { get; } = vuMeterViewModel;

    public EditorsHostViewModel EditorsHostViewModel { get; } = editorsHostViewModel;

    public MediaPluginsHostViewModel MediaPluginsHostViewModel { get; } = mediaPluginsHostViewModel;

    public ApplianceControlsViewModel ApplianceControlsViewModel { get; } = applianceControlsViewModel;
}