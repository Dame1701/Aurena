// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Core.Playback;
using Serilog;

namespace Aurena.OsIntegration;

/// <summary>
///     Keeps Windows awake while something is playing.
///     <para>
///         Plain kernel32 — <c>SetThreadExecutionState</c>, the same shape as
///         <c>MacSleepInhibitor</c>'s IOKit calls — so it needs none of the CsWinRT projections the
///         now-playing surface does.
///     </para>
///     <para>
///         <c>ES_SYSTEM_REQUIRED</c> without <c>ES_DISPLAY_REQUIRED</c>, so the screen is still free to switch
///         off — matching macOS, and closer to what a listener wants than the Linux arm can manage.
///     </para>
/// </summary>
internal sealed class WindowsSleepInhibitor : ISleepInhibitor
{
    [Flags]
    private enum ExecutionState : uint
    {
        SystemRequired = 0x00000001,
        Continuous = 0x80000000
    }

    private bool _held;

    public bool IsSupported => true;

    public void Acquire()
    {
        if (_held)
        {
            return;
        }

        // Continuous makes the request stick until it is cleared, rather than resetting the idle timer once.
        // It is thread-scoped, which is why Release must be reached from the same lane — and it is: both are
        // called only from SleepInhibitCoordinator's own serial lane.
        if (SetThreadExecutionState(ExecutionState.Continuous | ExecutionState.SystemRequired) == 0)
        {
            // Refusal is ordinary rather than exceptional, as on the other two platforms: the machine sleeps
            // as it would have.
            Log.Warning("Sleep hold: Windows would not take the execution-state request");
            return;
        }

        _held = true;
    }

    public void Release()
    {
        if (!_held)
        {
            return;
        }

        // Cleared first: a failed release must not leave a flag claiming the hold is still ours.
        _held = false;

        // Continuous alone is the documented way to clear every previous requirement.
        if (SetThreadExecutionState(ExecutionState.Continuous) == 0)
        {
            Log.Warning("Sleep hold: Windows would not clear the execution-state request");
        }
    }

    // Returns the previous state, or 0 for failure. Not SetLastError: the documentation defines no error
    // codes for it, so there is nothing to read back.
    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(ExecutionState flags);
}
