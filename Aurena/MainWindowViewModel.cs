// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Aurena.Core;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Avalonia;
using ReactiveUI;

namespace Aurena;

public class MainWindowViewModel : ReactiveObject
{
    private readonly ISkinService _skin;
    private bool _isMiniMode;

    public MainWindowViewModel(
        PlayerTransportViewModel playerTransportViewModel,
        VuMeterViewModel vuMeterViewModel,
        MediaPluginsHostViewModel mediaPluginsHostViewModel,
        EditorsHostViewModel editorsHostViewModel,
        MiniPlayerViewModel miniPlayerViewModel,
        AppEnvironment appEnvironment,
        IEnumerable<IShellOverlay> shellOverlays,
        ISkinService skinService,
        IShellSystemMenu? systemMenu = null)
    {
        _skin = skinService;
        PlayerTransportViewModel = playerTransportViewModel;
        MiniPlayer = miniPlayerViewModel;
        VuMeterViewModel = vuMeterViewModel;
        EditorsHostViewModel = editorsHostViewModel;
        MediaPluginsHostViewModel = mediaPluginsHostViewModel;
        IsKiosk = appEnvironment.IsKiosk;
        HasSystemMenu = appEnvironment.IsKiosk && systemMenu is not null;
        ToggleSystemMenuCommand = ReactiveCommand.Create(() => systemMenu?.Toggle());
        ShellOverlays = shellOverlays.ToArray();

        // A skin can dock the transport top or bottom; a live skin switch moves it (and the editors' gap)
        // immediately. Fired on the UI thread (startup apply and the Appearance combo both run there), so no
        // marshalling is needed.
        _skin.SkinChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(TransportRow));
            this.RaisePropertyChanged(nameof(EditorsMargin));
            this.RaisePropertyChanged(nameof(EditorOnRight));
            this.RaisePropertyChanged(nameof(CollapsedEditorWidth));
        };
    }

    public PlayerTransportViewModel PlayerTransportViewModel { get; }

    // The compact in-place player surface (AI lane + insight panel). Shown in the same window as the editors,
    // toggled by IsMiniMode — no separate window.
    public MiniPlayerViewModel MiniPlayer { get; }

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

    // The gap between the transport and the editors follows the transport: below the transport when it is
    // docked top, above it (the editors' bottom) when docked bottom — so a skin flipping the transport never
    // strands the spacing on the far side of the window.
    public Thickness EditorsMargin => _skin.TransportAtTop ? new Thickness(0, 10, 0, 0) : new Thickness(0, 0, 0, 10);

    // A skin can dock the editor panel to the right instead of the left; the view mirrors the shell columns
    // and the panel's own internal layout (icon bar to the outer edge) to match.
    public bool EditorOnRight => _skin.EditorOnRight;

    // A skin can set the collapsed editor-rail width (its border padding narrows the usable strip); null lets
    // the shell view fall back to its built-in default. The view applies the UI-zoom scale on top.
    public double? CollapsedEditorWidth => _skin.CollapsedEditorWidth;

    // Kiosk (appliance) mode hides desktop-only chrome — the mini player is a desktop feature, so its
    // launcher button is suppressed there and replaced by the kiosk system-menu gear.
    public bool IsKiosk { get; }

    // The kiosk chrome-bar gear is shown only in kiosk mode and only when a plugin contributed a system
    // menu to toggle (the kiosk plugin does). Opens/closes the plugin's overlay menu.
    public bool HasSystemMenu { get; }

    public ICommand ToggleSystemMenuCommand { get; }

    public VuMeterViewModel VuMeterViewModel { get; }

    public EditorsHostViewModel EditorsHostViewModel { get; }

    public MediaPluginsHostViewModel MediaPluginsHostViewModel { get; }

    // Full-window overlay layers contributed by plugins (e.g. the kiosk system controls). Rendered
    // stacked above the main grid; empty when no plugin contributes one.
    public IReadOnlyList<IShellOverlay> ShellOverlays { get; }
}
