// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Audora.Appliance;

// A Wi-Fi network visible to the kiosk. Signal is 0-100; Secured = needs a password; IsActive = the
// currently-connected one; IsSaved = NetworkManager already holds a profile (so no password needed).
public sealed record WifiNetwork(string Ssid, int Signal, bool Secured, bool IsActive, bool IsSaved);

public sealed record WifiActionResult(bool Success, string? Error);

// Manages Wi-Fi on the Pi appliance via NetworkManager (nmcli). Surfaced through the hidden kiosk
// system menu alongside power and display controls.
public interface IWifiService
{
    Task<bool> IsSupportedAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WifiNetwork>> ScanAsync(CancellationToken cancellationToken = default);

    Task<WifiActionResult> ConnectAsync(string ssid, string? password, bool hidden,
        CancellationToken cancellationToken = default);

    Task<WifiActionResult> DisconnectAsync(CancellationToken cancellationToken = default);
    Task<WifiActionResult> ForgetAsync(string ssid, CancellationToken cancellationToken = default);
}