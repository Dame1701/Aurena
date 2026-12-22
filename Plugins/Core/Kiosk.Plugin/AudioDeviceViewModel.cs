// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;

namespace Kiosk.Plugin;

// One selectable audio output row in the kiosk system menu. Tapping it makes this the default output.
internal sealed class AudioDeviceViewModel : ViewModelBase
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