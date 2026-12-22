// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Serilog;

namespace Aurena.OsIntegration;

/// <summary>
///     The native handle of the window the OS should hang Aurena's now-playing surface on.
///     <para>
///         Public because the Windows head reads it; only Windows needs it: <c>SystemMediaTransportControls</c> is obtained per-HWND, unlike the Mac's
///         process-wide info centre or MPRIS's connection-wide object. It is recorded here rather than read on
///         demand because <c>TryGetPlatformHandle</c> must be called on the UI thread, while the bridge is
///         driven from the bus lane — and a blocking hop from that lane to the UI thread risks the deadlock
///         where the UI thread is itself waiting on the bus.
///     </para>
///     <para>
///         So the window pushes its handle here as it is shown, on the UI thread, and the bridge reads a
///         single <see cref="nint" /> off-lane. Static because it is set
///         once from <c>App</c>'s start-up path, before any container exists to hold it.
///     </para>
/// </summary>
public static class OsWindowHandle
{
    private static nint _handle;

    /// <summary>
    ///     The current handle, or <see cref="nint.Zero" /> when no window has one yet. Read from whatever
    ///     thread asks — a single word, written through <see cref="Volatile" />, so never torn.
    /// </summary>
    public static nint Current => Volatile.Read(ref _handle);

    /// <summary>
    ///     Records the shell's handle. Call on the UI thread, once the window is shown — a window that has not
    ///     been shown has no native handle to give.
    ///     <para>
    ///         Called on every platform even though only Windows reads it: the value is harmless elsewhere (an
    ///         <c>NSWindow*</c>, an X11 window id) and a platform test here would be one more thing to keep in
    ///         step with the DI arms for no gain.
    ///     </para>
    /// </summary>
    internal static void Set(Window window)
    {
        try
        {
            Volatile.Write(ref _handle, window.TryGetPlatformHandle()?.Handle ?? nint.Zero);
        }
        catch (Exception ex)
        {
            // Never worth failing start-up for: without a handle the Windows overlay simply does not appear,
            // and every other platform never asked.
            Log.Debug(ex, "OS integration: the shell's window handle could not be read");
        }
    }
}
