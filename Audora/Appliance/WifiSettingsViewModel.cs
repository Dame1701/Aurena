// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using ReactiveUI;

namespace Audora.Appliance;

// The kiosk Wi-Fi panel: scans visible networks, connects (with an on-screen-keyboard password prompt
// for secured ones), and manages saved networks (disconnect / forget). Lives on its own rather than
// inside ApplianceControlsViewModel so the network flow stays single-responsibility.
public sealed class WifiSettingsViewModel : ReactiveObject
{
    private readonly IWifiService _wifiService;
    private WifiNetworkViewModel? _selected;
    private bool _isSupported;
    private bool _isScanning;
    private bool _isConnecting;
    private bool _isConnectFormVisible;
    private bool _isManualEntry;
    private string _manualSsid = string.Empty;
    private string _password = string.Empty;
    private string _connectTargetSsid = string.Empty;
    private string _statusMessage = string.Empty;
    private string? _currentSsid;

    public WifiSettingsViewModel(IWifiService wifiService)
    {
        _wifiService = wifiService;

        ScanCommand = ReactiveCommand.CreateFromTask(ScanAsync);
        OpenManualCommand = ReactiveCommand.Create(() => OpenConnectForm(manual: true, network: null));
        ConfirmConnectCommand = ReactiveCommand.CreateFromTask(ConfirmConnectAsync);
        CancelConnectCommand = ReactiveCommand.Create(CancelConnect);
        DisconnectCommand = ReactiveCommand.CreateFromTask(DisconnectAsync);
    }

    public ObservableCollection<WifiNetworkViewModel> Networks { get; } = [];

    public bool IsSupported
    {
        get => _isSupported;
        private set => this.RaiseAndSetIfChanged(ref _isSupported, value);
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set => this.RaiseAndSetIfChanged(ref _isScanning, value);
    }

    public bool IsConnecting
    {
        get => _isConnecting;
        private set => this.RaiseAndSetIfChanged(ref _isConnecting, value);
    }

    public bool IsConnectFormVisible
    {
        get => _isConnectFormVisible;
        private set => this.RaiseAndSetIfChanged(ref _isConnectFormVisible, value);
    }

    public bool IsManualEntry
    {
        get => _isManualEntry;
        private set => this.RaiseAndSetIfChanged(ref _isManualEntry, value);
    }

    public string ManualSsid
    {
        get => _manualSsid;
        set => this.RaiseAndSetIfChanged(ref _manualSsid, value);
    }

    public string Password
    {
        get => _password;
        set => this.RaiseAndSetIfChanged(ref _password, value);
    }

    // The SSID shown (read-only) at the top of the connect form when connecting to a listed network.
    public string ConnectTargetSsid
    {
        get => _connectTargetSsid;
        private set => this.RaiseAndSetIfChanged(ref _connectTargetSsid, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public string? CurrentSsid
    {
        get => _currentSsid;
        private set
        {
            this.RaiseAndSetIfChanged(ref _currentSsid, value);
            this.RaisePropertyChanged(nameof(IsConnected));
        }
    }

    public bool IsConnected => !string.IsNullOrEmpty(CurrentSsid);

    public ReactiveCommand<Unit, Unit> ScanCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenManualCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> DisconnectCommand { get; }

    // Cheap capability probe used to decide whether to show the Wi-Fi entry in the system menu,
    // without the cost of a full scan.
    public async Task DetectSupportAsync()
    {
        IsSupported = await _wifiService.IsSupportedAsync();
    }

    public async Task InitializeAsync()
    {
        CancelConnect();
        await DetectSupportAsync();
        if (IsSupported)
        {
            await ScanAsync();
        }
    }

    private async Task ScanAsync()
    {
        if (!IsSupported || IsScanning)
        {
            return;
        }

        IsScanning = true;
        try
        {
            var networks = await _wifiService.ScanAsync();
            Networks.Clear();
            foreach (var network in networks)
            {
                Networks.Add(new WifiNetworkViewModel(network, OnSelectAsync, OnForgetAsync));
            }

            CurrentSsid = networks.FirstOrDefault(n => n.IsActive)?.Ssid;
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task OnSelectAsync(WifiNetworkViewModel network)
    {
        if (IsConnecting)
        {
            return;
        }

        if (network.IsActive)
        {
            StatusMessage = $"Connected to {network.Ssid}.";
            return;
        }

        if (network.Secured && !network.IsSaved)
        {
            OpenConnectForm(manual: false, network);
            return;
        }

        await ConnectAsync(network.Ssid, password: null, hidden: false);
    }

    private async Task OnForgetAsync(WifiNetworkViewModel network)
    {
        if (IsConnecting)
        {
            return;
        }

        var result = await _wifiService.ForgetAsync(network.Ssid);
        if (!result.Success)
        {
            StatusMessage = result.Error ?? "Could not forget network.";
        }

        await ScanAsync();
    }

    private void OpenConnectForm(bool manual, WifiNetworkViewModel? network)
    {
        IsManualEntry = manual;
        _selected = network;
        ConnectTargetSsid = network?.Ssid ?? string.Empty;
        ManualSsid = string.Empty;
        Password = string.Empty;
        StatusMessage = string.Empty;
        IsConnectFormVisible = true;
    }

    private async Task ConfirmConnectAsync()
    {
        var ssid = IsManualEntry ? ManualSsid.Trim() : _selected?.Ssid ?? string.Empty;
        if (string.IsNullOrEmpty(ssid))
        {
            StatusMessage = "Enter a network name.";
            return;
        }

        await ConnectAsync(ssid, Password, hidden: IsManualEntry);
    }

    private void CancelConnect()
    {
        IsConnectFormVisible = false;
        Password = string.Empty;
        StatusMessage = string.Empty;
    }

    private async Task ConnectAsync(string ssid, string? password, bool hidden)
    {
        if (IsConnecting)
        {
            return;
        }

        IsConnecting = true;
        StatusMessage = $"Connecting to {ssid}…";
        try
        {
            var result = await _wifiService.ConnectAsync(ssid, password, hidden);
            if (result.Success)
            {
                IsConnectFormVisible = false;
                Password = string.Empty;
                await ScanAsync();
                StatusMessage = $"Connected to {ssid}.";
            }
            else
            {
                StatusMessage = result.Error ?? "Connection failed.";
            }
        }
        finally
        {
            IsConnecting = false;
        }
    }

    private async Task DisconnectAsync()
    {
        if (IsConnecting)
        {
            return;
        }

        IsConnecting = true;
        try
        {
            var result = await _wifiService.DisconnectAsync();
            if (!result.Success)
            {
                StatusMessage = result.Error ?? "Could not disconnect.";
            }

            await ScanAsync();
        }
        finally
        {
            IsConnecting = false;
        }
    }
}
