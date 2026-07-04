// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core;
using Aurena.UI;
using Aurena.UI.Common;
using ReactiveUI;

namespace Aurena;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    VuMeterViewModel vuMeterViewModel,
    MediaPluginsHostViewModel mediaPluginsHostViewModel,
    EditorsHostViewModel editorsHostViewModel,
    AppEnvironment appEnvironment,
    IEnumerable<IShellOverlay> shellOverlays,
    IShellSystemMenu? systemMenu = null) : ReactiveObject
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;

    // Kiosk (appliance) mode hides desktop-only chrome — the mini player is a desktop feature, so its
    // launcher button is suppressed there and replaced by the kiosk system-menu gear.
    public bool IsKiosk { get; } = appEnvironment.IsKiosk;

    // The kiosk chrome-bar gear is shown only in kiosk mode and only when a plugin contributed a system
    // menu to toggle (the kiosk plugin does). Opens/closes the plugin's overlay menu.
    public bool HasSystemMenu { get; } = appEnvironment.IsKiosk && systemMenu is not null;

    public ICommand ToggleSystemMenuCommand { get; } = ReactiveCommand.Create(() => systemMenu?.Toggle());

    public VuMeterViewModel VuMeterViewModel { get; } = vuMeterViewModel;

    public EditorsHostViewModel EditorsHostViewModel { get; } = editorsHostViewModel;

    public MediaPluginsHostViewModel MediaPluginsHostViewModel { get; } = mediaPluginsHostViewModel;

    // Full-window overlay layers contributed by plugins (e.g. the kiosk system controls). Rendered
    // stacked above the main grid; empty when no plugin contributes one.
    public IReadOnlyList<IShellOverlay> ShellOverlays { get; } = shellOverlays.ToArray();
}