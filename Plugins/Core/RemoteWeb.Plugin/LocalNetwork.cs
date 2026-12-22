// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RemoteWeb.Plugin;

// Finds the machine's LAN address. Used both to put the real IP in the server certificate's SAN
// (so IP-based HTTPS validates) and to build the "connect a device" URL/QR — a phone can't resolve
// the `.local` mDNS name, but it can always reach the raw IPv4 address.
internal static class LocalNetwork
{
    // Read the LAN address straight off the network interfaces. Resolving Dns.GetHostName()
    // via Dns.GetHostEntry throws "nodename nor servname provided or not known" on macOS when
    // the host isn't in /etc/hosts, so we never go through DNS here.
    public static IPAddress? GetPrimaryLanIp()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == OperationalStatus.Up &&
                         ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
            .Select(ua => ua.Address)
            .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork &&
                                  !IPAddress.IsLoopback(ip) &&
                                  !IsLinkLocal(ip));
    }

    // 169.254.0.0/16 — APIPA link-local; not a usable LAN address.
    private static bool IsLinkLocal(IPAddress ip)
    {
        var bytes = ip.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }
}