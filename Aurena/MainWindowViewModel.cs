// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Linq;
using Aurena.UI;
using Aurena.UI.Common;
using ReactiveUI;

namespace Aurena;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    VuMeterViewModel vuMeterViewModel,
    MediaPluginsHostViewModel mediaPluginsHostViewModel,
    EditorsHostViewModel editorsHostViewModel,
    IEnumerable<IShellOverlay> shellOverlays) : ReactiveObject
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;

    public VuMeterViewModel VuMeterViewModel { get; } = vuMeterViewModel;

    public EditorsHostViewModel EditorsHostViewModel { get; } = editorsHostViewModel;

    public MediaPluginsHostViewModel MediaPluginsHostViewModel { get; } = mediaPluginsHostViewModel;

    // Full-window overlay layers contributed by plugins (e.g. the kiosk system controls). Rendered
    // stacked above the main grid; empty when no plugin contributes one.
    public IReadOnlyList<IShellOverlay> ShellOverlays { get; } = shellOverlays.ToArray();
}