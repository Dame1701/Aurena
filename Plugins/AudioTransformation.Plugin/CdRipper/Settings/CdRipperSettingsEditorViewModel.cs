// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using AudioTransformation.Plugin.CdRipper.Settings;
using Audora.Core.MessageBus;
using Audora.UI.Editors;
using Audora.UI.Icons;
using ReactiveUI;

namespace AudioTransformation.Plugin.CdRipper.Settings;

public class CdRipperSettingsEditorViewModel : EditorViewModel
{
    private static readonly string[] ParanoiaModeValues = Enum.GetNames<ParanoiaMode>();

    private readonly IDiscService _discService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly CdRipperSettings _settings;

    public CdRipperSettingsEditorViewModel(
        IDiscService discService,
        CdRipperSettings settings,
        IMemoryMessageBus messageBus)
    {
        _discService = discService;
        _settings = settings;
        _messageBus = messageBus;

        ParanoiaModeIndex = Math.Max(0, Array.IndexOf(ParanoiaModeValues, settings.ParanoiaMode.ToString()));

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public static IReadOnlyList<string> ParanoiaModeNames { get; } =
        ["Full paranoia (recommended)", "Overlap detection only", "Disabled (fastest)"];

    public override IconDescriptor Icon => GeometryIcons.CdRip;
    public override string FriendlyName => "CD Ripper";
    public override string EditorName => "CdRipper";

    public IReadOnlyList<CdDriveInfo> AvailableDrives
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = [];

    public CdDriveInfo? SelectedDrive
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int ParanoiaModeIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    public override async Task InitialiseAsync()
    {
        var drives = await _discService.GetAvailableDrivesAsync();
        AvailableDrives = drives;
        SelectedDrive = drives.FirstOrDefault(d => d.Device == _settings.Device)
                        ?? drives.FirstOrDefault();
    }

    private void Apply()
    {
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
