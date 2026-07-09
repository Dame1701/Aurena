// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using ReactiveUI;

namespace Aurena;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    VuMeterViewModel vuMeterViewModel,
    MediaPluginsHostViewModel mediaPluginsHostViewModel,
    EditorsHostViewModel editorsHostViewModel,
    MiniPlayerViewModel miniPlayerViewModel,
    AppEnvironment appEnvironment,
    IEnumerable<IShellOverlay> shellOverlays,
    ISkinService skinService,
    IShellSystemMenu? systemMenu = null) : ReactiveObject
{
    private readonly ISkinService _skin = skinService;
    private bool _isMiniMode;

    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;

    // The compact in-place player surface (AI lane + insight panel). Shown in the same window as the editors,
    // toggled by IsMiniMode — no separate window.
    public MiniPlayerViewModel MiniPlayer { get; } = miniPlayerViewModel;

    // When true the window is in compact mini mode: the editors/plugins grid is hidden and the mini content is
    // shown, and the window is sized down. Drives content visibility only — the window sizing is the view's
    // ShellWindowModeController.
    public bool IsMiniMode
    {
        get => _isMiniMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isMiniMode, value);
            this.RaisePropertyChanged(nameof(TransportRow));
        }
    }

    // The transport docks to the window bottom in the normal shell (row 2) but stays on top in mini mode
    // (row 0), preserving the mini layout. A skin can pull it to the top in the normal shell too. Row 1
    // always holds the active content (editors or mini panel).
    public int TransportRow => IsMiniMode ? 0 : (_skin.TransportAtTop ? 0 : 2);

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