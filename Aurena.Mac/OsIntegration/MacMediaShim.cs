// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Core;
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

/// <summary>
///     The macOS now-playing surface Aurena talks to, declared once — the flat C ABI exported by
///     <c>libAurenaMediaShim.dylib</c> (built from <c>Aurena/macOS/shim/AurenaMediaShim.m</c> and staged
///     into the bundle's <c>Contents/MacOS</c>).
///     <para>
///         Only the plumbing lives here, in the style of <c>MacCoreAudio</c>: what to push and when belongs
///         to <see cref="MacNowPlayingBridge" />, and the shim owns the main-thread hop and the artwork
///         decode so no caller on this side has to think about either.
///     </para>
/// </summary>
internal static class MacMediaShim
{
    /// <summary>
    ///     The exact file name, not a stem: the loader is asked for what the build actually produced, so a
    ///     missing shim fails as "not there" rather than as a guess at a name that never existed.
    /// </summary>
    internal const string Library = "libAurenaMediaShim.dylib";

    /// <summary>
    ///     A button press coming back from the surface. <paramref name="value" /> carries the position in
    ///     seconds for a seek and is unused for everything else.
    ///     <para>
    ///         A delegate rather than an <c>[UnmanagedCallersOnly]</c> function pointer because that needs
    ///         <c>unsafe</c>, which this codebase's native surfaces deliberately stay free of. The caller
    ///         must hold the instance alive for as long as the shim may call it — see
    ///         <see cref="MacNowPlayingBridge" />.
    ///     </para>
    /// </summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void CommandCallback(int command, double value);

    // The shim's own command numbering, mapped explicitly below rather than cast from
    // NowPlayingCommandKind's ordinal: reordering that enum must not silently turn "next" into "stop".
    private const int CommandPlay = 0;
    private const int CommandPause = 1;
    private const int CommandToggle = 2;
    private const int CommandNext = 3;
    private const int CommandPrevious = 4;
    private const int CommandStop = 5;
    private const int CommandSeek = 6;

    // Matches the shim's AurenaState* enum.
    private const int StateStopped = 0;
    private const int StatePlaying = 1;
    private const int StatePaused = 2;

    /// <summary>
    ///     Turns a code the shim raised into the command it stands for, or false for one this build does
    ///     not know — a shim newer than the managed side, which is a thing to ignore rather than crash on
    ///     inside a callback the OS is waiting on.
    /// </summary>
    internal static bool TryMapCommand(int command, double value, out NowPlayingCommand mapped)
    {
        switch (command)
        {
            case CommandPlay:
                mapped = NowPlayingCommand.Play;
                return true;
            case CommandPause:
                mapped = NowPlayingCommand.Pause;
                return true;
            case CommandToggle:
                mapped = NowPlayingCommand.Toggle;
                return true;
            case CommandNext:
                mapped = NowPlayingCommand.Next;
                return true;
            case CommandPrevious:
                mapped = NowPlayingCommand.Previous;
                return true;
            case CommandStop:
                mapped = NowPlayingCommand.Stop;
                return true;
            case CommandSeek:
                // A negative or non-finite position is the OS asking for something that cannot be honoured;
                // the floor keeps it inside the track rather than passing nonsense to the play service.
                mapped = NowPlayingCommand.Seek(
                    double.IsFinite(value) && value > 0
                        ? TimeSpan.FromSeconds(value)
                        : TimeSpan.Zero);
                return true;
            default:
                mapped = default;
                return false;
        }
    }

    /// <summary>The shim's code for a player state.</summary>
    internal static int StateCode(PlayerState state) => state switch
    {
        PlayerState.Playing => StatePlaying,
        PlayerState.Paused => StatePaused,
        _ => StateStopped
    };

    [DllImport(Library)]
    internal static extern void aurena_np_set_command_callback(CommandCallback callback);

    [DllImport(Library)]
    internal static extern void aurena_np_enable([MarshalAs(UnmanagedType.U1)] bool acceptCommands);

    [DllImport(Library)]
    internal static extern void aurena_np_disable();

    [DllImport(Library)]
    internal static extern void aurena_np_set_track(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? title,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? collection,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? artist,
        int trackNumber,
        double durationSeconds,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? artworkPath);

    [DllImport(Library)]
    internal static extern void aurena_np_clear_track();

    [DllImport(Library)]
    internal static extern void aurena_np_set_state(int state);

    [DllImport(Library)]
    internal static extern void aurena_np_set_anchor(
        double elapsedSeconds, double durationSeconds, [MarshalAs(UnmanagedType.U1)] bool isPlaying);
}
