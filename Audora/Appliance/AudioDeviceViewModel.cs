// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Audora.Appliance;

// One selectable audio output row in the kiosk system menu. Tapping it makes this the default output.
public sealed class AudioDeviceViewModel : ReactiveObject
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
        AudioOutputKind.Hdmi => MaterialIconKind.VideoInputHdmi,
        AudioOutputKind.Usb => MaterialIconKind.UsbPort,
        AudioOutputKind.Bluetooth => MaterialIconKind.BluetoothAudio,
        _ => MaterialIconKind.VolumeHigh
    };

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}
