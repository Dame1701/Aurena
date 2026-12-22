// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using ReactiveUI;

namespace AudioTransformation.Plugin.CdRipper;

// The CD Ripper editor auto-saves: choosing a drive or paranoia mode persists on change, with no Apply
// button. Persistence is suppressed while the async drive load selects the saved drive, so that programmatic
// selection isn't mistaken for a user pick.
internal class CdRipperSettingsEditorViewModel : EditorViewModel
{
    private static readonly string[] ParanoiaModeValues = Enum.GetNames<ParanoiaMode>();

    private readonly IDiscService _discService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly CdRipperSettings _settings;
    private bool _suppressPersist = true;

    public CdRipperSettingsEditorViewModel(
        IDiscService discService,
        CdRipperSettings settings,
        IMemoryMessageBus messageBus)
    {
        _discService = discService;
        _settings = settings;
        _messageBus = messageBus;

        ParanoiaModeIndex = Math.Max(0, Array.IndexOf(ParanoiaModeValues, settings.ParanoiaMode.ToString()));

        // Seeding done; the drive load re-suppresses around its own programmatic selection.
        _suppressPersist = false;
    }

    public static IReadOnlyList<string> ParanoiaModeNames { get; } =
        ["Full paranoia (recommended)", "Overlap detection only", "Disabled (fastest)"];

    public override IconDescriptor Icon => GeometryIcons.CdRip;
    public override string FriendlyName => "CD Ripper";
    public override string EditorName => "CdRipper";
    public override bool IsTabEditor => true;

    public IReadOnlyList<CdDriveInfo> AvailableDrives
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public CdDriveInfo? SelectedDrive
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public int ParanoiaModeIndex
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public override async Task InitialiseAsync()
    {
        var drives = await _discService.GetAvailableDrivesAsync();
        AvailableDrives = drives;

        // Restoring the saved drive is not a user edit, so don't persist it.
        _suppressPersist = true;
        SelectedDrive = drives.FirstOrDefault(d => d.Device == _settings.Device)
                        ?? drives.FirstOrDefault();
        _suppressPersist = false;
    }

    private void Persist()
    {
        if (_suppressPersist)
        {
            return;
        }

        if (SelectedDrive is { } drive)
        {
            _settings.Device = drive.Device;
        }

        _settings.ParanoiaMode = Enum.Parse<ParanoiaMode>(ParanoiaModeValues[ParanoiaModeIndex]);

        _messageBus.Publish(new CdRipperSettingsChangedEvent(
            _settings.Device,
            _settings.ParanoiaMode));
    }
}