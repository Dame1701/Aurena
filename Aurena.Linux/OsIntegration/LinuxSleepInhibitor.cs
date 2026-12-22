// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;
using Serilog;
using Tmds.DBus.Protocol;

namespace Aurena.OsIntegration;

/// <summary>
///     Keeps a Linux session awake while something is playing, through the freedesktop inhibit portal.
///     <para>
///         The portal rather than logind directly, because it is the one mechanism that works identically
///         inside the Flatpak and out of it — <c>org.freedesktop.portal.*</c> is always reachable from a
///         sandbox, where <c>org.freedesktop.login1</c> would need a hole opening in the manifest for it.
///     </para>
///     <para>
///         Unlike macOS, this does <b>not</b> leave the display free to sleep. Linux has no split between
///         idle system sleep and idle display sleep: the idle timer drives both, so inhibiting it keeps the
///         screen on too. That is the platform's shape rather than a choice here — the alternative flag,
///         <c>SUSPEND</c>, blocks a deliberate suspend as well (closing the lid), which is further from what
///         <see cref="MacSleepInhibitor" /> does, not closer.
///     </para>
/// </summary>
internal sealed class LinuxSleepInhibitor : ISleepInhibitor, IDisposable
{
    private const string PortalService = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string InhibitInterface = "org.freedesktop.portal.Inhibit";
    private const string RequestInterface = "org.freedesktop.portal.Request";

    /// <summary>
    ///     <c>INHIBIT_FLAG_IDLE</c>. The closest thing Linux has to the Mac's
    ///     <c>PreventUserIdleSystemSleep</c>: it stops the idle timer that would otherwise suspend the
    ///     machine, without blocking a suspend the user asked for.
    /// </summary>
    private const uint InhibitIdle = 8;

    /// <summary>Shown to the user by some shells when they ask what is keeping the session awake.</summary>
    private const string Reason = "Aurena is playing audio";

    private readonly Lock _gate = new();

    private DBusConnection? _connection;

    // The portal hands back a Request object path, and closing that is what lifts the hold — there is no
    // handle to release. Written by the lane through Release() and by the reply arriving on a pool thread,
    // hence the gate: this is the one piece of state two threads genuinely share.
    private string? _requestPath;

    // Bumped on every transition, so a reply that lands after the user has already stopped playing can tell
    // that its own request is stale and close it immediately rather than leaving the machine awake.
    private int _generation;

    private bool _wanted;

    /// <summary>
    ///     Whether there is a session bus to ask at all. The portal's own presence is not probed: that costs
    ///     a round trip at start-up for a feature that is off by default, and a machine with a session bus
    ///     but no portal fails the same way the Mac does when the power assertion is refused — it simply
    ///     sleeps as it would have.
    /// </summary>
    public bool IsSupported => DBusAddress.Session is not null;

    public void Acquire()
    {
        // Called only from SleepInhibitCoordinator's bus lane, which is serial, so _wanted needs no guard
        // against another Acquire or Release — only against the replies below, which never touch it.
        if (_wanted)
        {
            return;
        }

        _wanted = true;
        _ = HoldAsync(Interlocked.Increment(ref _generation));
    }

    public void Release()
    {
        if (!_wanted)
        {
            return;
        }

        _wanted = false;

        // Bumped before the path is taken, so a request still in flight is already stale by the time its
        // reply arrives and closes itself.
        Interlocked.Increment(ref _generation);

        string? path;
        lock (_gate)
        {
            path = _requestPath;
            _requestPath = null;
        }

        if (path is not null)
        {
            _ = CloseAsync(path);
        }
    }

    public void Dispose()
    {
        Release();

        var connection = _connection;
        _connection = null;
        connection?.Dispose();
    }

    private async Task HoldAsync(int generation)
    {
        try
        {
            if (Connection() is not { } connection)
            {
                return;
            }

            var path = await connection
                .CallMethodAsync(
                    InhibitMessage(connection),
                    static (Message message, object? _) => message.GetBodyReader().ReadObjectPathAsString())
                .ConfigureAwait(false);

            Keep(path, generation);
        }
        catch (Exception ex)
        {
            // Refusal is ordinary rather than exceptional, exactly as it is on macOS: the machine sleeps as
            // it would have. Nothing is retried — a portal that said no once will say no again, and a retry
            // loop against it is worse than the hold's absence.
            Log.Warning(ex, "Sleep hold: the inhibit portal would not hold the session awake");
        }
    }

    private void Keep(string path, int generation)
    {
        // Playback stopped while the portal was still thinking about it. Close the hold we were just given
        // rather than storing one nothing will ever release.
        if (Volatile.Read(ref _generation) != generation)
        {
            _ = CloseAsync(path);
            return;
        }

        string? superseded;
        lock (_gate)
        {
            superseded = _requestPath;
            _requestPath = path;
        }

        // Defensive: two holds should never be outstanding, and if they somehow are, the older one is the
        // one nothing is tracking any more.
        if (superseded is not null)
        {
            _ = CloseAsync(superseded);
        }
    }

    private async Task CloseAsync(string requestPath)
    {
        try
        {
            if (Connection() is not { } connection)
            {
                return;
            }

            await connection.CallMethodAsync(CloseMessage(connection, requestPath)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Best-effort by nature, as the seam says: the hold is scoped to this connection, so a process
            // that dies drops it anyway, and so does the portal when the connection closes.
            Log.Debug(ex, "Sleep hold: the inhibit request could not be closed");
        }
    }

    // Built in their own methods rather than inline above because MessageWriter is a ref struct: it cannot
    // live across an await, so the message is finished and handed over before any call is made.
    private static MessageBuffer InhibitMessage(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: PortalService,
            path: PortalPath,
            @interface: InhibitInterface,
            member: "Inhibit",
            signature: "sua{sv}");

        // No parent window: Aurena's X11 handle is of no use to the portal here, and an inhibit is not a
        // request that needs a dialogue parented to anything.
        writer.WriteString(string.Empty);
        writer.WriteUInt32(InhibitIdle);
        writer.WriteDictionary(new Dictionary<string, VariantValue> { ["reason"] = Reason });

        return writer.CreateMessage();
    }

    private static MessageBuffer CloseMessage(DBusConnection connection, string requestPath)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: PortalService,
            path: requestPath,
            @interface: RequestInterface,
            member: "Close");

        return writer.CreateMessage();
    }

    // Opened on first use and kept, rather than one connection per hold: a hold lasts an album, and the
    // portal drops every request belonging to a connection when it goes away — which is the behaviour
    // Dispose relies on.
    private DBusConnection? Connection()
    {
        if (_connection is { } existing)
        {
            return existing;
        }

        if (DBusAddress.Session is not { } address)
        {
            return null;
        }

        lock (_gate)
        {
            return _connection ??= new DBusConnection(address);
        }
    }
}
