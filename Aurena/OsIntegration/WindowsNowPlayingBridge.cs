// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Core;
using Aurena.Core.Playback;
using Serilog;

namespace Aurena.OsIntegration;

/// <summary>
///     The Windows arm of the now-playing seam: the media overlay above the volume flyout, and with it the
///     hardware media keys.
///     <para>
///         The work is done by <c>SmtcNowPlayingBridge</c> in <c>Aurena.Platform.Windows</c>, which this
///         delegates to. That indirection is not a choice — <c>SystemMediaTransportControls</c> exists only in
///         the CsWinRT projections published as the <c>net10.0-windows</c> target framework, and a
///         <c>net10.0</c> project may not reference one (NU1201). So the platform assembly is built beside the
///         host and loaded reflectively.
///     </para>
///     <para>
///         Deliberately the same shape as <see cref="MacNowPlayingBridge" />, which faces the same question
///         about a native half sitting next to the executable: a cheap <c>File.Exists</c> in the constructor
///         answers "is my other half here?", and the expensive load waits for the first
///         <see cref="Enable" />. On Windows the saving is larger than on the Mac — the projections are some
///         24 MB of metadata — and the reason identical: this feature is off by default, so none of it belongs
///         on the launch path.
///     </para>
/// </summary>
internal sealed class WindowsNowPlayingBridge : INowPlayingBridge
{
    private const string PlatformAssembly = "Aurena.Platform.Windows.dll";
    private const string BridgeType = "Aurena.Platform.Windows.SmtcNowPlayingBridge";

    /// <summary>Whether the platform assembly is sitting next to us. A file check, not a load.</summary>
    private readonly bool _available;

    private INowPlayingBridge? _inner;

    /// <summary>
    ///     Set once the load has been tried and failed, so a broken or mismatched assembly is not re-loaded on
    ///     every push — which would turn one failure into one per track.
    /// </summary>
    private bool _loadFailed;

    public WindowsNowPlayingBridge()
        => _available = File.Exists(Path.Combine(AppContext.BaseDirectory, PlatformAssembly));

    /// <summary>
    ///     What the overlay can honour, reported without loading anything — the flags are a fact about
    ///     Windows, not about the assembly, and the settings section needs them before the user has touched a
    ///     switch. No <see cref="NowPlayingCapabilities.Volume" />: the overlay carries no fader.
    /// </summary>
    public NowPlayingCapabilities Capabilities
        => _available
            ? NowPlayingCapabilities.NowPlaying | NowPlayingCapabilities.TransportCommands
                                                | NowPlayingCapabilities.Seek
            : NowPlayingCapabilities.None;

    public event EventHandler<NowPlayingCommand>? CommandReceived;

    public void Enable(bool acceptCommands) => Inner()?.Enable(acceptCommands);

    // Only if it was ever loaded: Disable must not be what brings 24 MB of projections in.
    public void Disable() => _inner?.Disable();

    public void SetTrack(NowPlayingTrack? track) => _inner?.SetTrack(track);

    public void SetPlaybackState(PlayerState state) => _inner?.SetPlaybackState(state);

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
        => _inner?.SetPositionAnchor(elapsed, duration, isPlaying);

    /// <summary>
    ///     Nothing to forward: the overlay has no volume control, so the inner bridge's own
    ///     <c>SetVolume</c> is empty too and calling it would only be ceremony.
    /// </summary>
    public void SetVolume(float? volume, bool isMuted)
    {
    }

    /// <summary>
    ///     The platform bridge, loading it on first use. Null when there is nothing to load or the load
    ///     failed — in which case every push above is a no-op and the surface simply never appears.
    /// </summary>
    private INowPlayingBridge? Inner()
    {
        if (_inner is { } loaded)
        {
            return loaded;
        }

        if (!_available || _loadFailed)
        {
            return null;
        }

        // Tried once, whatever happens.
        _loadFailed = true;

        try
        {
            var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, PlatformAssembly));
            var type = assembly.GetType(BridgeType, throwOnError: true)!;

            // The constructor's shape is the contract with the other assembly, since neither side can name a
            // type in the other. The two mapping delegates are passed in rather than duplicated over there,
            // so the rules they carry stay in the host where a test can reach them.
            var inner = Activator.CreateInstance(
                type,
                (Func<nint>)(() => OsWindowHandle.Current),
                (Func<int, NowPlayingCommand?>)MapButton,
                (Func<PlayerState, int>)WindowsMediaCommands.PlaybackStatusFor);

            if (inner is not INowPlayingBridge bridge)
            {
                Log.Warning(
                    "Now playing: {Type} in {Assembly} is not an INowPlayingBridge — the Windows overlay is unavailable",
                    BridgeType, PlatformAssembly);
                return null;
            }

            bridge.CommandReceived += OnInnerCommand;
            _inner = bridge;
            _loadFailed = false;
            return bridge;
        }
        catch (Exception ex)
        {
            // A publish without the platform assembly's dependencies, or a framework mismatch. The feature is
            // optional, so this is a warning and a no-op rather than anything louder.
            Log.Warning(ex, "Now playing: {Assembly} could not be loaded", PlatformAssembly);
            return null;
        }
    }

    private static NowPlayingCommand? MapButton(int button)
        => WindowsMediaCommands.TryMapButton(button, out var command) ? command : null;

    private void OnInnerCommand(object? sender, NowPlayingCommand command)
        => CommandReceived?.Invoke(this, command);
}
