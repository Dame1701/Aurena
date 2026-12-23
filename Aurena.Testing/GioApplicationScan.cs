// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;

namespace Aurena.Testing;

/// <summary>
///     On Windows, GIO's DllMain starts a background scan of every registered application, file association and
///     installed package. For several seconds it holds hundreds of registry key handles, then releases most of
///     them. GIO loads with the first GStreamer plugin that links it (typefindfunctions, for example), so a
///     handle count taken soon after that moves on its own.
/// </summary>
public static class GioApplicationScan
{
    /// <summary>
    ///     Blocks until the scan has finished, by asking GIO for a default handler. Does nothing off Windows.
    /// </summary>
    public static void WaitUntilDone()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var handler = g_app_info_get_default_for_uri_scheme("aurena-handle-baseline");
        if (handler != 0)
        {
            g_object_unref(handler);
        }
    }

    [DllImport("gio-2.0-0.dll")]
    private static extern nint g_app_info_get_default_for_uri_scheme(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string scheme);

    [DllImport("gobject-2.0-0.dll")]
    private static extern void g_object_unref(nint instance);
}
