// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using Aurena.UI.Icons;
using ReactiveUI;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Appliance;

// One selectable audio output row in the kiosk system menu. Tapping it makes this the default output.
internal sealed class AudioDeviceViewModel : ReactiveObject
{
    public AudioDeviceViewModel(AudioOutput output, Func<AudioDeviceViewModel, Task> select)
    {
        Id = output.Id;
        Name = output.Name;
        IsCurrent = output.IsDefault;
        Kind = output.Kind;

        SelectCommand = ReactiveCommand.CreateFromTask(() => select(this));
    }

    public string Id { get; }
    public string Name { get; }
    public bool IsCurrent { get; }
    public AudioOutputKind Kind { get; }

    public IconDescriptor Icon => Kind switch
    {
        AudioOutputKind.Hdmi => PackIconPhosphorIconsKind.Television,
        AudioOutputKind.Usb => PackIconPhosphorIconsKind.Usb,
        AudioOutputKind.Bluetooth => PackIconPhosphorIconsKind.BluetoothConnected,
        _ => PackIconPhosphorIconsKind.SpeakerHigh
    };

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}