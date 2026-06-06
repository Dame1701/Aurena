// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Audora.Appliance;

// In-memory stand-in for NmcliWifiService used under --testmode so the kiosk Wi-Fi panel can be
// exercised on a dev box with no Wi-Fi radio. Holds mutable network state so connect/disconnect/forget
// visibly update the list, and adds small delays so the scan and connect spinners actually show.
public sealed class FakeWifiService : IWifiService
{
    private readonly List<WifiNetwork> _networks =
    [
        new("Audora Test Net", 92, Secured: false, IsActive: true, IsSaved: true),
        new("Living Room 5G", 78, Secured: true, IsActive: false, IsSaved: true),
        new("Neighbour-2.4", 54, Secured: true, IsActive: false, IsSaved: false),
        new("CoffeeShop Guest", 33, Secured: false, IsActive: false, IsSaved: false)
    ];

    public Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

    public async Task<IReadOnlyList<WifiNetwork>> ScanAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(600), cancellationToken);
        return _networks
            .OrderByDescending(n => n.IsActive)
            .ThenByDescending(n => n.Signal)
            .ToList();
    }

    public async Task<WifiActionResult> ConnectAsync(string ssid, string? password, bool hidden, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken);

        var existing = _networks.FirstOrDefault(n => n.Ssid == ssid);
        if (existing is { Secured: true } && string.IsNullOrEmpty(password) && !existing.IsSaved)
        {
            return new WifiActionResult(false, "Secrets were required, but not provided.");
        }

        SetActive(ssid, secured: existing?.Secured ?? !string.IsNullOrEmpty(password), hidden);
        return new WifiActionResult(true, null);
    }

    public async Task<WifiActionResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
        for (var i = 0; i < _networks.Count; i++)
        {
            if (_networks[i].IsActive)
            {
                _networks[i] = _networks[i] with { IsActive = false };
            }
        }

        return new WifiActionResult(true, null);
    }

    public async Task<WifiActionResult> ForgetAsync(string ssid, CancellationToken cancellationToken = default)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken);
        var index = _networks.FindIndex(n => n.Ssid == ssid);
        if (index >= 0)
        {
            _networks[index] = _networks[index] with { IsActive = false, IsSaved = false };
        }

        return new WifiActionResult(true, null);
    }

    private void SetActive(string ssid, bool secured, bool hidden)
    {
        for (var i = 0; i < _networks.Count; i++)
        {
            if (_networks[i].IsActive)
            {
                _networks[i] = _networks[i] with { IsActive = false };
            }
        }

        var index = _networks.FindIndex(n => n.Ssid == ssid);
        if (index >= 0)
        {
            _networks[index] = _networks[index] with { IsActive = true, IsSaved = true };
        }
        else
        {
            _networks.Add(new WifiNetwork(ssid, hidden ? 60 : 70, secured, IsActive: true, IsSaved: true));
        }
    }
}
