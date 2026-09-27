// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Playback;
using Windows.Media;
using Windows.Storage.Streams;

namespace Aurena.Platform.Windows;

/// <summary>
///     Windows' own now-playing surface: the media overlay that appears above the volume flyout, the one the
///     hardware media keys are routed to.
///     <para>
///         The only type in Aurena that needs a platform-specific target framework, which is the whole reason
///         this assembly exists — see the project file. It is reached by reflection from
///         <c>WindowsNowPlayingBridge</c> in the host, so nothing here may be renamed without renaming it
///         there: the type name is a string on the other side, and the compiler cannot help.
///     </para>
///     <para>
///         Everything that could be decided in ordinary, testable code has been left in the host
///         (<c>WindowsMediaCommands</c>) precisely because <c>Aurena.Tests</c> cannot reference this
///         assembly. What remains here is the interop and nothing else.
///     </para>
/// </summary>
public sealed class SmtcNowPlayingBridge : INowPlayingBridge
{
    private readonly Func<int, NowPlayingCommand?> _mapButton;
    private readonly Func<PlayerState, int> _playbackStatus;

    /// <summary>
    ///     Reads the handle of the window the overlay should belong to, asked again on each claim rather than
    ///     captured once — see <see cref="Enable" />.
    /// </summary>
    private readonly Func<nint> _windowHandle;

    private SystemMediaTransportControls? _controls;

    /// <summary>The window the current <see cref="_controls" /> was obtained for.</summary>
    private nint _boundTo;

    private bool _acceptCommands;

    /// <summary>
    ///     Built by the host's reflective load, which is why the argument types are all framework ones: the
    ///     host cannot name a type in this assembly, so the constructor's shape is the contract between them.
    ///     The two mapping delegates come from the host so that the rules they carry stay testable there.
    /// </summary>
    public SmtcNowPlayingBridge(
        Func<nint> windowHandle,
        Func<int, NowPlayingCommand?> mapButton,
        Func<PlayerState, int> playbackStatus)
    {
        _windowHandle = windowHandle;
        _mapButton = mapButton;
        _playbackStatus = playbackStatus;
    }

    /// <summary>
    ///     No <see cref="NowPlayingCapabilities.Volume" />: the overlay carries no fader, and the level beside
    ///     it is the system mixer's — not Aurena's to move, exactly as on macOS.
    /// </summary>
    public NowPlayingCapabilities Capabilities
        => NowPlayingCapabilities.NowPlaying | NowPlayingCapabilities.TransportCommands
                                             | NowPlayingCapabilities.Seek;

    public event EventHandler<NowPlayingCommand>? CommandReceived;

    public void Enable(bool acceptCommands)
    {
        _acceptCommands = acceptCommands;

        // Asked for afresh every time, because the answer changes: the splash owns the main window at
        // start-up and the real shell replaces it, and the mini-player replaces it again. SMTC is bound to
        // one HWND for its lifetime, so a changed handle means a new claim rather than an updated one —
        // this is the re-bind the plan left to be decided, and deciding it on the handle covers both cases
        // with one rule.
        var handle = _windowHandle();
        if (handle == nint.Zero)
        {
            // No window yet. Nothing is retried on a timer: the next push asks again, and pushes are
            // frequent enough (every track and every play/pause) that the overlay appears as soon as
            // there is somewhere to hang it.
            return;
        }

        if (_controls is not null && _boundTo == handle)
        {
            ApplyButtons();
            return;
        }

        Release();

        _controls = SystemMediaTransportControlsInterop.GetForWindow(handle);
        _boundTo = handle;
        _controls.ButtonPressed += OnButtonPressed;
        _controls.PlaybackPositionChangeRequested += OnPositionChangeRequested;
        _controls.IsEnabled = true;
        ApplyButtons();
    }

    public void Disable()
    {
        // IsEnabled = false takes the overlay away, and the handlers come off with it: a surface that stopped
        // updating but kept its handlers would go on swallowing the media keys while showing nothing.
        Release();
    }

    public void SetTrack(NowPlayingTrack? track)
    {
        if (Claimed() is not { } controls)
        {
            return;
        }

        var updater = controls.DisplayUpdater;
        if (track is null)
        {
            updater.ClearAll();
            updater.Update();
            return;
        }

        updater.Type = MediaPlaybackType.Music;
        updater.MusicProperties.Title = track.Title;
        updater.MusicProperties.AlbumTitle = track.CollectionName;
        updater.MusicProperties.Artist = track.Artist;

        // The overlay shows no number, but SMTC carries it and other consumers of the session do.
        // Non-negative only: 0 means "this source does not number its tracks", and the setter is unsigned.
        updater.MusicProperties.TrackNumber = track.TrackNumber > 0 ? (uint)track.TrackNumber : 0u;

        // From a URI rather than a StorageFile: CreateFromFile needs StorageFile.GetFileFromPathAsync, which
        // is asynchronous, and this method is not. A file:// URI is resolved lazily by Windows itself, off
        // this thread, which is also what keeps the decode off the caller's.
        updater.Thumbnail = ThumbnailFor(track.ArtworkPath);

        updater.Update();
    }

    public void SetPlaybackState(PlayerState state)
    {
        if (Claimed() is { } controls)
        {
            controls.PlaybackStatus = (MediaPlaybackStatus)_playbackStatus(state);
        }
    }

    public void SetPositionAnchor(TimeSpan elapsed, TimeSpan duration, bool isPlaying)
    {
        if (Claimed() is not { } controls)
        {
            return;
        }

        // Windows interpolates the bar from these, so they are pushed at the four moments that move it and
        // never per tick. A track with no known duration gets no timeline at all rather than a zero-length
        // one, which the overlay would draw as a finished bar.
        if (duration <= TimeSpan.Zero)
        {
            return;
        }

        var position = elapsed < TimeSpan.Zero
            ? TimeSpan.Zero
            : elapsed > duration
                ? duration
                : elapsed;

        controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
        {
            StartTime = TimeSpan.Zero,
            MinSeekTime = TimeSpan.Zero,
            Position = position,
            MaxSeekTime = duration,
            EndTime = duration
        });
    }

    /// <summary>
    ///     Nothing to do: the overlay has no volume control of its own (see <see cref="Capabilities" />), so
    ///     there is no level to advertise and nothing that could fight the DAC under bit-perfect output.
    /// </summary>
    public void SetVolume(float? volume, bool isMuted)
    {
    }

    private static RandomAccessStreamReference? ThumbnailFor(string? artworkPath)
    {
        if (string.IsNullOrWhiteSpace(artworkPath) || !Path.IsPathRooted(artworkPath))
        {
            return null;
        }

        try
        {
            return RandomAccessStreamReference.CreateFromUri(new Uri(artworkPath, UriKind.Absolute));
        }
        catch (UriFormatException)
        {
            // A path Windows will not take as a URI. The card is worth showing without its cover.
            return null;
        }
    }

    /// <summary>The controls, or null when the surface is not currently claimed.</summary>
    private SystemMediaTransportControls? Claimed() => _controls;

    // Which buttons the overlay offers, and so which media keys Windows routes here. All of them follow the
    // one toggle: with commands declined the card still shows, but nothing is enabled and the keys go to
    // whichever player wants them.
    private void ApplyButtons()
    {
        if (_controls is not { } controls)
        {
            return;
        }

        controls.IsPlayEnabled = _acceptCommands;
        controls.IsPauseEnabled = _acceptCommands;
        controls.IsStopEnabled = _acceptCommands;
        controls.IsNextEnabled = _acceptCommands;
        controls.IsPreviousEnabled = _acceptCommands;
    }

    private void Release()
    {
        if (_controls is not { } controls)
        {
            return;
        }

        _controls = null;
        _boundTo = nint.Zero;

        controls.ButtonPressed -= OnButtonPressed;
        controls.PlaybackPositionChangeRequested -= OnPositionChangeRequested;
        controls.DisplayUpdater.ClearAll();
        controls.DisplayUpdater.Update();
        controls.IsEnabled = false;
    }

    // Both handlers arrive on a Windows thread pool thread, and nothing may escape from either: an exception
    // crossing back into WinRT takes the process down from inside a callback the system is waiting on.
    private void OnButtonPressed(
        SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        try
        {
            if (_mapButton((int)args.Button) is { } command)
            {
                CommandReceived?.Invoke(this, command);
            }
        }
        catch (Exception)
        {
            // Swallowed deliberately: this assembly has no logger of its own (the host owns Serilog and this
            // is reached by reflection), and a button that cannot be handled is not worth the process.
        }
    }

    private void OnPositionChangeRequested(
        SystemMediaTransportControls sender, PlaybackPositionChangeRequestedEventArgs args)
    {
        try
        {
            var position = args.RequestedPlaybackPosition;
            CommandReceived?.Invoke(
                this, NowPlayingCommand.Seek(position < TimeSpan.Zero ? TimeSpan.Zero : position));
        }
        catch (Exception)
        {
        }
    }
}
