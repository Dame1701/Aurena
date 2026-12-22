// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using Aurena.Core.Playback;
using Serilog;
using Tmds.DBus.Protocol;

namespace Aurena.OsIntegration;

/// <summary>
///     The single object an MPRIS player exposes, at <see cref="MprisProtocol.ObjectPath" />: the two
///     <c>org.mpris.MediaPlayer2*</c> interfaces plus the <c>Properties</c> and <c>Introspectable</c>
///     boilerplate every D-Bus object owes its callers.
///     <para>
///         Dispatch only. What the answers <i>are</i> comes from the <see cref="MprisState" /> snapshot the
///         bridge swaps in, and what the requests <i>do</i> is handed straight back out through
///         <see cref="CommandRequested" /> — so the one thing this class must get right is that a reply is
///         sent to every call, including the ones it does not understand. A D-Bus caller that is never
///         answered blocks until its own timeout, and <c>playerctl</c> waits 25 seconds.
///     </para>
/// </summary>
internal sealed class MprisPlayerObject(Func<MprisState> state, string desktopEntry) : IPathMethodHandler
{
    /// <summary>
    ///     Raised on the connection's own read thread, never the bus lane. The bridge passes it through to
    ///     the coordinator, which treats it as the external entry point it is.
    /// </summary>
    internal event EventHandler<NowPlayingCommand>? CommandRequested;

    public string Path => MprisProtocol.ObjectPath;

    /// <summary>
    ///     False: this is one object, not a tree. A player with no track list has no children, and claiming
    ///     otherwise would have us answering for paths we know nothing about.
    /// </summary>
    public bool HandlesChildPaths => false;

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        try
        {
            Dispatch(context);
        }
        catch (Exception ex)
        {
            // Never let this escape. The connection's handler loop treats an exception from here as a
            // reason to tear the connection down, which would take the surface away for the rest of the
            // session because one client sent one malformed argument.
            Log.Error(ex, "Now playing: MPRIS call {Interface}.{Member} failed",
                context.Request.InterfaceAsString, context.Request.MemberAsString);

            if (!context.ReplySent)
            {
                context.ReplyError("org.freedesktop.DBus.Error.Failed", "The request could not be handled.");
            }
        }

        return ValueTask.CompletedTask;
    }

    private void Dispatch(MethodContext context)
    {
        var request = context.Request;
        switch (request.InterfaceAsString)
        {
            case MprisProtocol.PlayerInterface:
                HandlePlayer(context, request.MemberAsString);
                return;
            case MprisProtocol.RootInterface:
                HandleRoot(context, request.MemberAsString);
                return;
            case MprisProtocol.PropertiesInterface:
                HandleProperties(context, request.MemberAsString);
                return;
            case MprisProtocol.IntrospectableInterface when request.MemberAsString == "Introspect":
                ReplyIntrospection(context);
                return;
            default:
                context.ReplyError(
                    "org.freedesktop.DBus.Error.UnknownInterface",
                    $"Aurena serves no interface {request.InterfaceAsString}.");
                return;
        }
    }

    // ── The transport verbs ──────────────────────────────────────────────────────

    private void HandlePlayer(MethodContext context, string? member)
    {
        // Seek and SetPosition carry arguments, so they are read here rather than mapped by name.
        switch (member)
        {
            case "Seek":
                SeekRelative(context);
                return;
            case "SetPosition":
                SeekAbsolute(context);
                return;
            case "OpenUri":
                // Answered, not acted on: SupportedUriSchemes and SupportedMimeTypes are both empty, so a
                // client following the specification never calls this. One that does gets a clear refusal
                // rather than silence.
                context.ReplyError(
                    "org.freedesktop.DBus.Error.NotSupported",
                    "Aurena plays from its own library, not from a URI.");
                return;
        }

        if (!MprisProtocol.TryMapMember(member, out var command))
        {
            context.ReplyError(
                "org.freedesktop.DBus.Error.UnknownMethod",
                $"The player has no method {member}.");
            return;
        }

        // The reply goes first, and says nothing but "heard". Playback is driven on Aurena's own lanes, and
        // a client must not be held open while a track is loaded off a NAS.
        ReplyEmpty(context);
        Request(command);
    }

    private void SeekRelative(MethodContext context)
    {
        // Relative, in microseconds, and signed — the specification's own scrub-by-five-seconds shape.
        // Resolved against where playback is now, which only this side knows.
        var reader = context.Request.GetBodyReader();
        var offset = MprisProtocol.FromMicroseconds(reader.ReadInt64());
        var current = state().PositionAt(Stopwatch.GetTimestamp());

        ReplyEmpty(context);

        var target = current + offset;
        Request(NowPlayingCommand.Seek(target < TimeSpan.Zero ? TimeSpan.Zero : target));
    }

    private void SeekAbsolute(MethodContext context)
    {
        var reader = context.Request.GetBodyReader();
        var trackPath = reader.ReadObjectPathAsString();
        var position = MprisProtocol.FromMicroseconds(reader.ReadInt64());

        ReplyEmpty(context);

        // The track id is a guard, not decoration: the specification has it precisely so a seek racing a
        // track change is dropped rather than applied to whatever happens to be playing now.
        var track = state().Track;
        if (track is null || trackPath != MprisProtocol.TrackPathFor(track.Id))
        {
            return;
        }

        Request(NowPlayingCommand.Seek(position < TimeSpan.Zero ? TimeSpan.Zero : position));
    }

    // ── The root interface ───────────────────────────────────────────────────────

    private void HandleRoot(MethodContext context, string? member)
    {
        switch (member)
        {
            // Both advertised false, and so both no-ops. Quitting is the shutdown sequence's business and
            // raising needs a window this has no business knowing about; a client reads CanQuit/CanRaise
            // and does not offer either.
            case "Quit":
            case "Raise":
                ReplyEmpty(context);
                return;
            default:
                context.ReplyError(
                    "org.freedesktop.DBus.Error.UnknownMethod",
                    $"The root object has no method {member}.");
                return;
        }
    }

    // ── Properties ───────────────────────────────────────────────────────────────

    private void HandleProperties(MethodContext context, string? member)
    {
        var reader = context.Request.GetBodyReader();
        switch (member)
        {
            case "GetAll":
            {
                var @interface = reader.ReadString();
                using var writer = context.CreateReplyWriter("a{sv}");
                writer.WriteDictionary(PropertiesOf(@interface));
                context.Reply(writer.CreateMessage());
                return;
            }

            case "Get":
            {
                var @interface = reader.ReadString();
                var property = reader.ReadString();
                if (!PropertiesOf(@interface).TryGetValue(property, out var value))
                {
                    context.ReplyError(
                        "org.freedesktop.DBus.Error.UnknownProperty",
                        $"{@interface} has no property {property}.");
                    return;
                }

                using var writer = context.CreateReplyWriter("v");
                writer.WriteVariant(value);
                context.Reply(writer.CreateMessage());
                return;
            }

            case "Set":
            {
                var @interface = reader.ReadString();
                var property = reader.ReadString();
                var value = reader.ReadVariantValue();
                SetProperty(context, @interface, property, value);
                return;
            }

            default:
                context.ReplyError(
                    "org.freedesktop.DBus.Error.UnknownMethod",
                    $"org.freedesktop.DBus.Properties has no method {member}.");
                return;
        }
    }

    private void SetProperty(MethodContext context, string @interface, string property, VariantValue value)
    {
        // Volume is the only writable property on either interface. Rate is fixed at 1.0 and the rest are
        // read-only by specification.
        if (@interface != MprisProtocol.PlayerInterface || property != "Volume")
        {
            context.ReplyError(
                "org.freedesktop.DBus.Error.PropertyReadOnly",
                $"{@interface}.{property} cannot be set.");
            return;
        }

        ReplyEmpty(context);

        var current = state();
        if (!current.AcceptCommands || !current.VolumeIsOurs)
        {
            // Not ours to move: under bit-perfect output the fader drives the DAC's own volume, and honouring
            // this would have the desktop fighting the hardware. Dropped quietly — the client is following
            // the specification, which gives no way to advertise the property as inert.
            return;
        }

        Request(NowPlayingCommand.SetVolume((float)Math.Clamp(value.GetDouble(), 0.0, 1.0)));
    }

    private Dictionary<string, VariantValue> PropertiesOf(string @interface)
    {
        var current = state();
        return @interface switch
        {
            MprisProtocol.RootInterface => new Dictionary<string, VariantValue>
            {
                ["Identity"] = "Aurena",
                ["DesktopEntry"] = desktopEntry,
                ["CanQuit"] = false,
                ["CanRaise"] = false,
                ["HasTrackList"] = false,
                ["SupportedUriSchemes"] = new Array<string>(),
                ["SupportedMimeTypes"] = new Array<string>()
            },
            MprisProtocol.PlayerInterface => new Dictionary<string, VariantValue>
            {
                ["PlaybackStatus"] = MprisProtocol.PlaybackStatusFor(current.State),
                ["Metadata"] = current.BuildMetadata(),
                ["Position"] = MprisProtocol.ToMicroseconds(current.PositionAt(Stopwatch.GetTimestamp())),
                ["Volume"] = current.VolumeToReport,
                // Fixed: Aurena has no rate control, and saying so keeps clients from drawing one.
                ["Rate"] = 1.0,
                ["MinimumRate"] = 1.0,
                ["MaximumRate"] = 1.0,
                // All of these hang off the media-keys toggle. CanControl false is the specification's way
                // of saying "show what is playing, offer no buttons", which is exactly the second switch.
                ["CanControl"] = current.AcceptCommands,
                ["CanPlay"] = current.AcceptCommands,
                ["CanPause"] = current.AcceptCommands,
                ["CanGoNext"] = current.AcceptCommands,
                ["CanGoPrevious"] = current.AcceptCommands,
                // Seeking additionally needs something to seek within: a stream or a retro module with no
                // known duration has nowhere to drag to.
                ["CanSeek"] = current.AcceptCommands && current.Duration > TimeSpan.Zero
            },
            _ => []
        };
    }

    // ── Introspection ────────────────────────────────────────────────────────────

    private static void ReplyIntrospection(MethodContext context)
    {
        using var writer = context.CreateReplyWriter("s");
        writer.WriteIntrospectionXml(
            [RootInterfaceXml, PlayerInterfaceXml, IntrospectionXml.DBusProperties, IntrospectionXml.DBusIntrospectable],
            []);
        context.Reply(writer.CreateMessage());
    }

    private void Request(NowPlayingCommand command) => CommandRequested?.Invoke(this, command);

    private static void ReplyEmpty(MethodContext context)
    {
        using var writer = context.CreateReplyWriter(null);
        context.Reply(writer.CreateMessage());
    }

    // Hand-written because the interfaces are fixed by the specification and never change: this is a
    // transcription of it, not something derived from the code above. `d-feet` and `gdbus introspect` read
    // it, and a client that trusts introspection over trial and error needs it to be right.
    private static ReadOnlyMemory<byte> RootInterfaceXml => """
        <interface name="org.mpris.MediaPlayer2">
          <method name="Raise"/>
          <method name="Quit"/>
          <property name="CanQuit" type="b" access="read"/>
          <property name="CanRaise" type="b" access="read"/>
          <property name="HasTrackList" type="b" access="read"/>
          <property name="Identity" type="s" access="read"/>
          <property name="DesktopEntry" type="s" access="read"/>
          <property name="SupportedUriSchemes" type="as" access="read"/>
          <property name="SupportedMimeTypes" type="as" access="read"/>
        </interface>

        """u8.ToArray();

    private static ReadOnlyMemory<byte> PlayerInterfaceXml => """
        <interface name="org.mpris.MediaPlayer2.Player">
          <method name="Next"/>
          <method name="Previous"/>
          <method name="Pause"/>
          <method name="PlayPause"/>
          <method name="Stop"/>
          <method name="Play"/>
          <method name="Seek">
            <arg direction="in" type="x" name="Offset"/>
          </method>
          <method name="SetPosition">
            <arg direction="in" type="o" name="TrackId"/>
            <arg direction="in" type="x" name="Position"/>
          </method>
          <method name="OpenUri">
            <arg direction="in" type="s" name="Uri"/>
          </method>
          <signal name="Seeked">
            <arg type="x" name="Position"/>
          </signal>
          <property name="PlaybackStatus" type="s" access="read"/>
          <property name="Rate" type="d" access="read"/>
          <property name="Metadata" type="a{sv}" access="read"/>
          <property name="Volume" type="d" access="readwrite"/>
          <property name="Position" type="x" access="read"/>
          <property name="MinimumRate" type="d" access="read"/>
          <property name="MaximumRate" type="d" access="read"/>
          <property name="CanGoNext" type="b" access="read"/>
          <property name="CanGoPrevious" type="b" access="read"/>
          <property name="CanPlay" type="b" access="read"/>
          <property name="CanPause" type="b" access="read"/>
          <property name="CanSeek" type="b" access="read"/>
          <property name="CanControl" type="b" access="read"/>
        </interface>

        """u8.ToArray();
}
