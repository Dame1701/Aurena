// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.UI.Icons;
using Material.Icons;
using ReactiveUI;

namespace Audora.Appliance;

// The kiosk audio-output section: lists the system outputs (switches the default on tap, so playback
// follows immediately) and offers a Bluetooth scan that pairs/connects a speaker, which then appears as
// a selectable output. Lives on its own so the output flow stays single-responsibility.
public sealed class AudioOutputViewModel : ReactiveObject
{
    private readonly IAudioOutputService _audioService;
    private readonly IBluetoothService _bluetoothService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly bool _isKiosk;
    private string? _selectedSinkId;
    private bool _isSupported;
    private bool _isBluetoothSupported;
    private bool _isScanningBluetooth;
    private bool _isBusy;
    private bool _loadingVolume;
    private double _volume;
    private bool _isMuted;
    private string _statusMessage = string.Empty;

    public AudioOutputViewModel(
        IAudioOutputService audioService,
        IBluetoothService bluetoothService,
        IMemoryMessageBus messageBus,
        AppEnvironment environment)
    {
        _audioService = audioService;
        _bluetoothService = bluetoothService;
        _messageBus = messageBus;
        _isKiosk = environment.IsKiosk;

        ScanBluetoothCommand = ReactiveCommand.CreateFromTask(ScanBluetoothAsync);
        SetVolumeCommand = ReactiveCommand.CreateFromTask<int>(percent => _audioService.SetVolumeAsync(percent));
        ToggleMuteCommand = ReactiveCommand.CreateFromTask(ToggleMuteAsync);

        // Apply slider changes to the default sink, but skip values we loaded ourselves and sample the
        // drag so the volume tracks live while moving without firing a pactl call per pixel.
        this.WhenAnyValue(x => x.Volume)
            .Skip(1)
            .Where(_ => !_loadingVolume)
            .Sample(TimeSpan.FromMilliseconds(150), TaskPoolScheduler.Default)
            .Select(volume => (int)volume)
            .InvokeCommand(SetVolumeCommand);
    }

    public ObservableCollection<AudioDeviceViewModel> Outputs { get; } = [];
    public ObservableCollection<BluetoothDeviceViewModel> BluetoothDevices { get; } = [];

    public bool IsSupported
    {
        get => _isSupported;
        private set => this.RaiseAndSetIfChanged(ref _isSupported, value);
    }

    public bool IsBluetoothSupported
    {
        get => _isBluetoothSupported;
        private set => this.RaiseAndSetIfChanged(ref _isBluetoothSupported, value);
    }

    public bool IsScanningBluetooth
    {
        get => _isScanningBluetooth;
        private set => this.RaiseAndSetIfChanged(ref _isScanningBluetooth, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    // Master volume (0-100) of the selected output. Two-way bound to the section's slider.
    public double Volume
    {
        get => _volume;
        set => this.RaiseAndSetIfChanged(ref _volume, value);
    }

    // Mute state of the selected output, toggled by tapping the speaker icon.
    public bool IsMuted
    {
        get => _isMuted;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isMuted, value);
            this.RaisePropertyChanged(nameof(VolumeIcon));
        }
    }

    public IconDescriptor VolumeIcon => IsMuted ? MaterialIconKind.VolumeOff : MaterialIconKind.VolumeHigh;

    public ReactiveCommand<Unit, Unit> ScanBluetoothCommand { get; }
    public ReactiveCommand<int, Unit> SetVolumeCommand { get; }
    public ReactiveCommand<Unit, Unit> ToggleMuteCommand { get; }

    // Re-read the available outputs (and Bluetooth availability) — called when the system menu opens.
    public async Task RefreshAsync()
    {
        await LoadOutputsAsync();
        IsBluetoothSupported = await _bluetoothService.IsSupportedAsync();
    }

    private async Task LoadOutputsAsync()
    {
        var outputs = await _audioService.GetOutputsAsync();

        // The user's pick is the source of truth, not pipewire's default sink: WirePlumber won't make an
        // unavailable (no-ELD) HDMI sink the default while an available Bluetooth sink exists, so reading
        // the default back would never move the tick to HDMI. Fall back to the system default only when
        // nothing is picked yet (startup) or the pick has vanished (e.g. the speaker disconnected).
        var currentId = _selectedSinkId is not null && outputs.Any(o => o.Id == _selectedSinkId)
            ? _selectedSinkId
            : outputs.FirstOrDefault(o => o.IsDefault)?.Id;

        Outputs.Clear();
        foreach (var output in outputs)
        {
            Outputs.Add(new AudioDeviceViewModel(output with { IsDefault = output.Id == currentId }, OnSelectAsync));
        }

        IsSupported = Outputs.Count > 0;

        // Point the PCM bridge at the chosen sink so it routes there explicitly (kiosk-only — desktop keeps
        // the bridge on autoaudiosink/default routing untouched).
        if (_isKiosk && currentId is not null)
        {
            _messageBus.Publish(new AudioOutputDeviceChangedEvent(currentId));
        }

        await LoadVolumeAsync();
    }

    // Pull the active output's volume into the slider without that assignment re-applying it, and its
    // mute state into the speaker icon.
    private async Task LoadVolumeAsync()
    {
        var volume = await _audioService.GetVolumeAsync();
        _loadingVolume = true;
        Volume = volume;
        _loadingVolume = false;
        IsMuted = await _audioService.GetMuteAsync();
    }

    private async Task ToggleMuteAsync()
    {
        var muted = !IsMuted;
        await _audioService.SetMuteAsync(muted);
        IsMuted = muted;
    }

    private async Task OnSelectAsync(AudioDeviceViewModel device)
    {
        if (_isBusy || device.IsCurrent)
        {
            return;
        }

        _isBusy = true;
        try
        {
            _selectedSinkId = device.Id;
            await _audioService.SetDefaultAsync(device.Id);
            AudioOutputPreference.Save(device);
            await LoadOutputsAsync();
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task ScanBluetoothAsync()
    {
        if (IsScanningBluetooth)
        {
            return;
        }

        IsScanningBluetooth = true;
        StatusMessage = "Scanning for Bluetooth devices…";
        try
        {
            var devices = await _bluetoothService.ScanAsync();
            BluetoothDevices.Clear();
            foreach (var device in devices.Where(d => !d.Connected))
            {
                BluetoothDevices.Add(new BluetoothDeviceViewModel(device, OnConnectBluetoothAsync));
            }

            StatusMessage = BluetoothDevices.Count == 0 ? "No new Bluetooth devices found." : string.Empty;
        }
        finally
        {
            IsScanningBluetooth = false;
        }
    }

    private async Task OnConnectBluetoothAsync(BluetoothDeviceViewModel device)
    {
        if (_isBusy)
        {
            return;
        }

        _isBusy = true;
        device.IsConnecting = true;
        StatusMessage = $"Connecting to {device.Name}…";
        try
        {
            var result = await _bluetoothService.ConnectAsync(device.Mac);
            if (result.Success)
            {
                BluetoothDevices.Clear();
                _selectedSinkId = null;
                AudioOutputPreference.SaveBluetooth(device.Mac);
                await LoadOutputsAsync();
                StatusMessage = string.Empty;
            }
            else
            {
                StatusMessage = result.Error ?? "Bluetooth connection failed.";
            }
        }
        finally
        {
            device.IsConnecting = false;
            _isBusy = false;
        }
    }
}
