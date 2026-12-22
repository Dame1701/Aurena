// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using static Aurena.Audio.GStreamer.Native.GstApi;

namespace Aurena.Audio.GStreamer.Native;

/// <summary>
///     A GLib main loop over the default context, which is where bus watches are dispatched. Only one thread
///     can own the context at a time; a second loop's <see cref="Run" /> waits until the first one stops.
/// </summary>
internal sealed class GstMainLoop
{
    private readonly nint _loop;
    private int _quit;

    public GstMainLoop()
    {
        GstNative.Init();
        _loop = g_main_loop_new(0, 0);
    }

    /// <summary>Dispatches until <see cref="Quit" />, then releases the loop.</summary>
    public void Run()
    {
        g_main_loop_run(_loop);
        g_main_loop_unref(_loop);
    }

    // Run cannot return before this is called, so the loop is still alive here.
    public void Quit()
    {
        if (Interlocked.Exchange(ref _quit, 1) == 0)
        {
            g_main_loop_quit(_loop);
        }
    }
}
