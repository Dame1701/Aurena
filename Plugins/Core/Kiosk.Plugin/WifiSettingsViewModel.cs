// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.UI;
using Aurena.UI.Extensions;
using ReactiveUI;

namespace Kiosk.Plugin;

// The kiosk Wi-Fi panel: scans visible networks, connects (with an on-screen-keyboard password prompt
// for secured ones), and manages saved networks (disconnect / forget). Lives on its own rather than
// inside KioskControlsViewModel so the network flow stays single-responsibility.
internal sealed class WifiSettingsViewModel : ViewModelBase
{
    private readonly IWifiService _wifiService;
    private WifiNetworkViewModel? _selected;

    public WifiSettingsViewModel(IWifiService wifiService)
    {
        _wifiService = wifiService;

        ScanCommand = ReactiveCommand.CreateFromTask(ScanAsync);
        OpenManualCommand = ReactiveCommand.Create(() => OpenConnectForm(true, null));
        ConfirmConnectCommand = ReactiveCommand.CreateFromTask(ConfirmConnectAsync);
        CancelConnectCommand = ReactiveCommand.Create(CancelConnect);
    }

    public ObservableCollection<WifiNetworkViewModel> Networks { get; } = [];

    public bool IsSupported
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsConnecting
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsConnectFormVisible
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsManualEntry
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ManualSsid
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Password
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The SSID shown (read-only) at the top of the connect form when connecting to a listed network.
    public string ConnectTargetSsid
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string StatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> ScanCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenManualCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmConnectCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelConnectCommand { get; }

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
            Networks.ReplaceWith(networks.Select(network =>
                new WifiNetworkViewModel(network, OnToggleAsync, OnForgetAsync)));
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task OnToggleAsync(WifiNetworkViewModel network)
    {
        if (IsConnecting)
        {
            return;
        }

        if (network.IsActive)
        {
            await DisconnectAsync();
            return;
        }

        if (network.Secured && !network.IsSaved)
        {
            OpenConnectForm(false, network);
            return;
        }

        await ConnectAsync(network.Ssid, null, false);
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

        await ConnectAsync(ssid, Password, IsManualEntry);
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
                StatusMessage = string.Empty;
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