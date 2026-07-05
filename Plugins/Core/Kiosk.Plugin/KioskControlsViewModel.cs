// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.UI;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using ReactiveUI;

namespace Kiosk.Plugin;

// Hidden kiosk controls (power + display resolution) for the Pi kiosk. The menu flyout is surfaced as a
// full-window shell overlay (IShellOverlay); its trigger is the host's chrome-bar gear button, which
// toggles it through IShellSystemMenu. Active only when running as the kiosk (IsKiosk) — on a normal
// desktop launch the whole control is collapsed and the host hides the gear.
internal sealed class KioskControlsViewModel : ViewModelBase, IShellOverlay, IShellSystemMenu
{
    private readonly IDisplayService _displayService;
    private readonly IPowerService _powerService;
    private bool _hasResolutionControls;
    private bool _isConfirmingRestart;
    private bool _isMenuOpen;
    private bool _isRestarting;
    private bool _isWifiOpen;
    private string _pendingResolutionLabel = string.Empty;
    private ResolutionTier? _pendingTier;

    public KioskControlsViewModel(
        AppEnvironment environment,
        IPowerService powerService,
        IDisplayService displayService,
        WifiSettingsViewModel wifi,
        AudioOutputViewModel audio)
    {
        _powerService = powerService;
        _displayService = displayService;
        Wifi = wifi;
        Audio = audio;
        IsKiosk = environment.IsKiosk;

        Resolutions =
        [
            new ResolutionOptionViewModel(ResolutionTier.Native, "Native", ApplyResolutionAsync),
            new ResolutionOptionViewModel(ResolutionTier.UltraHd4K, "4K", ApplyResolutionAsync),
            new ResolutionOptionViewModel(ResolutionTier.QuadHd2K, "2K", ApplyResolutionAsync),
            new ResolutionOptionViewModel(ResolutionTier.FullHd1080, "1080P", ApplyResolutionAsync),
            new ResolutionOptionViewModel(ResolutionTier.Hd720, "720P", ApplyResolutionAsync)
        ];

        ToggleMenuCommand = ReactiveCommand.Create(() => { IsMenuOpen = !IsMenuOpen; });
        CloseMenuCommand = ReactiveCommand.Create(() => { IsMenuOpen = false; });
        RebootCommand = ReactiveCommand.Create(Reboot);
        ShutdownCommand = ReactiveCommand.Create(Shutdown);
        RefreshResolutionsCommand = ReactiveCommand.CreateFromTask(RefreshResolutionsAsync);
        ConfirmRestartCommand = ReactiveCommand.CreateFromTask(ConfirmRestartAsync);
        CancelRestartCommand = ReactiveCommand.Create(CancelRestart);
        OpenWifiCommand = ReactiveCommand.CreateFromTask(OpenWifiAsync);
        CloseWifiCommand = ReactiveCommand.Create(() => { IsWifiOpen = false; });
        DetectWifiCommand = ReactiveCommand.CreateFromTask(Wifi.DetectSupportAsync);
        RefreshAudioCommand = ReactiveCommand.CreateFromTask(Audio.RefreshAsync);

        // Re-read the connected display + Wi-Fi availability each time the menu opens (handles
        // hot-plugging a screen, or the Wi-Fi radio coming/going).
        this.WhenAnyValue(x => x.IsMenuOpen)
            .Where(open => open)
            .Select(_ => Unit.Default)
            .InvokeCommand(RefreshResolutionsCommand);

        this.WhenAnyValue(x => x.IsMenuOpen)
            .Where(open => open)
            .Select(_ => Unit.Default)
            .InvokeCommand(DetectWifiCommand);

        this.WhenAnyValue(x => x.IsMenuOpen)
            .Where(open => open)
            .Select(_ => Unit.Default)
            .InvokeCommand(RefreshAudioCommand);
    }

    public bool IsKiosk { get; }

    public WifiSettingsViewModel Wifi { get; }

    public AudioOutputViewModel Audio { get; }

    public IReadOnlyList<ResolutionOptionViewModel> Resolutions { get; }

    public bool IsMenuOpen
    {
        get => _isMenuOpen;
        set => this.RaiseAndSetIfChanged(ref _isMenuOpen, value);
    }

    public bool HasResolutionControls
    {
        get => _hasResolutionControls;
        private set => this.RaiseAndSetIfChanged(ref _hasResolutionControls, value);
    }

    // Drives the full-screen "Switching resolution…" overlay shown while the kiosk session restarts
    // to reach a higher resolution (the driver can't enlarge the framebuffer live).
    public bool IsRestarting
    {
        get => _isRestarting;
        private set => this.RaiseAndSetIfChanged(ref _isRestarting, value);
    }

    // Drives the confirmation overlay shown before a restart-based resolution change, giving the user
    // a chance to cancel since the change restarts Aurena.
    public bool IsConfirmingRestart
    {
        get => _isConfirmingRestart;
        private set => this.RaiseAndSetIfChanged(ref _isConfirmingRestart, value);
    }

    public string PendingResolutionLabel
    {
        get => _pendingResolutionLabel;
        private set => this.RaiseAndSetIfChanged(ref _pendingResolutionLabel, value);
    }

    // Drives the Wi-Fi panel overlay opened from the system menu.
    public bool IsWifiOpen
    {
        get => _isWifiOpen;
        private set => this.RaiseAndSetIfChanged(ref _isWifiOpen, value);
    }

    public ReactiveCommand<Unit, Unit> ToggleMenuCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseMenuCommand { get; }
    public ReactiveCommand<Unit, Unit> RebootCommand { get; }
    public ReactiveCommand<Unit, Unit> ShutdownCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshResolutionsCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmRestartCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelRestartCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenWifiCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseWifiCommand { get; }
    public ReactiveCommand<Unit, Unit> DetectWifiCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshAudioCommand { get; }

    // IShellSystemMenu: the host chrome-bar gear button calls this to open/close the kiosk menu.
    public void Toggle() => IsMenuOpen = !IsMenuOpen;

    private async Task ApplyResolutionAsync(ResolutionTier tier)
    {
        var result = await Task.Run(() => _displayService.Apply(tier));
        if (result == ApplyResult.RestartRequired)
        {
            _pendingTier = tier;
            PendingResolutionLabel = LabelFor(tier);
            IsMenuOpen = false;
            IsConfirmingRestart = true;
            return;
        }

        await RefreshResolutionsAsync();
    }

    private async Task ConfirmRestartAsync()
    {
        if (_pendingTier is not { } tier)
        {
            IsConfirmingRestart = false;
            return;
        }

        IsConfirmingRestart = false;
        await Task.Run(() => _displayService.PrepareRestart(tier));
        await RestartKioskSessionAsync();
    }

    private void CancelRestart()
    {
        _pendingTier = null;
        IsConfirmingRestart = false;
    }

    // A higher resolution can't be set live; once confirmed the tier is persisted, so exit cleanly
    // with status 0 — aurena-run treats that as an intentional restart, relaunching the session at
    // native where ApplyPersisted steps down to the chosen tier. The brief delay lets the overlay paint.
    private async Task RestartKioskSessionAsync()
    {
        IsMenuOpen = false;
        IsRestarting = true;
        await Task.Delay(TimeSpan.FromSeconds(1));
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    private string LabelFor(ResolutionTier tier)
    {
        foreach (var option in Resolutions)
        {
            if (option.Tier == tier)
            {
                return option.Label;
            }
        }

        return tier.ToString();
    }

    private async Task RefreshResolutionsAsync()
    {
        var state = await Task.Run(_displayService.GetState);

        foreach (var option in Resolutions)
        {
            option.IsSupported = state.Supported.Contains(option.Tier);
            option.IsCurrent = state.Current == option.Tier;
        }

        HasResolutionControls = state.Supported.Count > 0;
    }

    private async Task OpenWifiAsync()
    {
        IsMenuOpen = false;
        IsWifiOpen = true;
        await Wifi.InitializeAsync();
    }

    private void Reboot()
    {
        IsMenuOpen = false;
        _powerService.Reboot();
    }

    private void Shutdown()
    {
        IsMenuOpen = false;
        _powerService.Shutdown();
    }
}