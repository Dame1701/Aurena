// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Kiosk.Plugin;

// A Wi-Fi network visible to the kiosk. Signal is 0-100; Secured = needs a password; IsActive = the
// currently-connected one; IsSaved = NetworkManager already holds a profile (so no password needed).
internal sealed record WifiNetwork(string Ssid, int Signal, bool Secured, bool IsActive, bool IsSaved);

internal sealed record WifiActionResult(bool Success, string? Error);

// Manages Wi-Fi on the Pi appliance via NetworkManager (nmcli). Surfaced through the hidden kiosk
// system menu alongside power and display controls.
internal interface IWifiService
{
    Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WifiNetwork>> ScanAsync(CancellationToken cancellationToken = default);

    Task<WifiActionResult> ConnectAsync(string ssid, string? password, bool hidden,
        CancellationToken cancellationToken = default);

    Task<WifiActionResult> DisconnectAsync(CancellationToken cancellationToken = default);
    Task<WifiActionResult> ForgetAsync(string ssid, CancellationToken cancellationToken = default);
}