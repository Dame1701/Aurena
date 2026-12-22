// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace Aurena.UI.Common;

/// <summary>
///     Turns a caught exception into one sentence a listener can act on, so what reaches the screen is a
///     reason rather than a stack-trace fragment. The exception itself still goes to the log, where the
///     detail belongs.
///     <para>
///         <b>Why not show <c>ex.Message</c>.</b> A framework message is written for whoever wrote the
///         framework: "Access to the path '/Volumes/NAS/Music' is denied.", "One or more errors occurred.
///         (Unable to read data from the transport connection: Connection reset by peer.)". It names a
///         mechanism the reader does not have, it is often several sentences of it, and where it is
///         useful it is useful to us — which is exactly what a log is for.
///     </para>
///     <para>
///         Each sentence names <i>what could not happen</i>, never the type that failed, and stops there.
///         The caller supplies its own context ("Backup failed."), because only the caller knows what the
///         reader was trying to do — this knows only why it did not work.
///     </para>
/// </summary>
public static class FriendlyError
{
    /// <summary>
    ///     What to say when nothing more specific is known. Deliberately short and deliberately not an
    ///     apology: the caller's context sentence already says what failed.
    /// </summary>
    internal const string Unknown = "Something went wrong.";

    private const int WindowsDiskFull = unchecked((int)0x80070070);
    private const int WindowsHandleDiskFull = unchecked((int)0x80070027);
    private const int UnixNoSpace = 28;

    /// <summary>
    ///     One plain sentence explaining <paramref name="ex" />, for display. Pair it with the caller's
    ///     own context and log the exception separately — this deliberately throws information away.
    /// </summary>
    public static string Describe(Exception ex)
    {
        // A faulted Task arrives wrapped, and the wrapper's own message ("One or more errors occurred")
        // describes the wrapping rather than the fault. Match on what actually went wrong.
        var cause = Unwrap(ex);

        return cause switch
        {
            UnauthorizedAccessException => "Aurena is not allowed to read or write there — check the folder's permissions.",
            FileNotFoundException or DirectoryNotFoundException => "The file or folder is no longer there.",
            PathTooLongException => "The path is too long for this system.",

            // Before the general IOException arm: all three derive from it. A full disk and a share that
            // has gone away are each worth separating from a file that simply will not open, because the
            // reader does something different about each.
            IOException disk when IsDiskFull(disk) => "There is no room left on the disk.",
            DriveNotFoundException => "That drive or share is not available.",
            IOException => "The file could not be read or written — it may be open in another program.",

            // Likewise before OperationCanceledException, which TaskCanceledException derives from: a
            // request that ran out of time is not the same as one the user stopped.
            TaskCanceledException { InnerException: TimeoutException } or TimeoutException =>
                "It took too long to answer and was given up on.",
            OperationCanceledException => "It was stopped before it finished.",

            HttpRequestException or SocketException => "The server could not be reached — check it is running and the address is right.",

            JsonException => "The file is not in a format Aurena understands.",

            _ => Unknown
        };
    }

    // Running out of room is reported as an ordinary IOException carrying the platform's own code: an
    // HRESULT on Windows, the raw errno on Unix. Both are checked because Aurena runs on both, and this
    // is the file failure a listener is most likely to hit — a rip or an export filling the disk.
    private static bool IsDiskFull(IOException ex)
        => ex.HResult is WindowsDiskFull or WindowsHandleDiskFull or UnixNoSpace;

    // Only the wrappers that carry nothing of their own are unwrapped, and only to their first real
    // cause: an AggregateException over several faults still describes the first, which is the one that
    // started the failure.
    private static Exception Unwrap(Exception ex) => ex switch
    {
        AggregateException aggregate when aggregate.InnerException is { } inner => Unwrap(inner),
        _ => ex
    };
}
