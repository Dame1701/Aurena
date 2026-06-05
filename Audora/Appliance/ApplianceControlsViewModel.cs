// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using ReactiveUI;

namespace Audora.Appliance;

// Hidden appliance controls (power + display resolution) for the Pi kiosk. Surfaced via an
// invisible top-left corner tap-zone in the main window, and only when running as the kiosk
// (IsKiosk) — on a normal desktop launch the whole control is collapsed.
public sealed class ApplianceControlsViewModel : ReactiveObject
{
    private readonly IDisplayService _displayService;
    private readonly IPowerService _powerService;
    private bool _hasResolutionControls;
    private bool _isMenuOpen;

    public ApplianceControlsViewModel(
        AppEnvironment environment,
        IPowerService powerService,
        IDisplayService displayService)
    {
        _powerService = powerService;
        _displayService = displayService;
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

        // Re-read the connected display each time the menu opens (handles hot-plugging a screen).
        this.WhenAnyValue(x => x.IsMenuOpen)
            .Where(open => open)
            .Select(_ => Unit.Default)
            .InvokeCommand(RefreshResolutionsCommand);
    }

    public bool IsKiosk { get; }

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

    public ReactiveCommand<Unit, Unit> ToggleMenuCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseMenuCommand { get; }
    public ReactiveCommand<Unit, Unit> RebootCommand { get; }
    public ReactiveCommand<Unit, Unit> ShutdownCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshResolutionsCommand { get; }

    private async Task ApplyResolutionAsync(ResolutionTier tier)
    {
        await Task.Run(() => _displayService.Apply(tier));
        await RefreshResolutionsAsync();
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
