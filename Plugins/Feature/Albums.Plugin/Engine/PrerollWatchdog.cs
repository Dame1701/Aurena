// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Engine;

/// <summary>
///     Notices a pipeline that was asked to start and never prerolled, has it start again once, and reports it if
///     the second attempt stalls too.
/// </summary>
/// <remarks>
///     <para>
///         decodebin can lose a race against a parser that pushes from its own task the moment it is activated:
///         aiffparse pushes its first buffer about 30 microseconds before decodebin links the pad it is pushing on,
///         gets not-linked and stops. decodebin swallows the error, so nothing reaches the bus and the pipeline sits
///         in its READY to PAUSED transition for good. In the app that is an AIFF track that never starts and says
///         nothing (GNOME bugzilla 740693 is the same family). Starting again from NULL rebuilds the decode chain,
///         and the race is rare enough that a second attempt practically always wins it.
///         AlbumPcmProvider now plays a local AIFF through a chain linked in advance, which cannot lose this race;
///         the watchdog stays for every pipeline decodebin still builds.
///     </para>
///     <para>
///         Both callbacks run on a timer thread while the watchdog's lock is held, so once <see cref="Dispose" />
///         returns neither is running or will run: the owner may then tear the pipeline down.
///     </para>
/// </remarks>
internal sealed class PrerollWatchdog : IDisposable
{
    /// <summary>
    ///     How long one attempt may take to preroll. A local file prerolls in tens of milliseconds (the AIFF and
    ///     WAV tests' whole runs take about 100 ms); the slow cases are a cold plugin load and a NAS disk spinning
    ///     up, which take seconds. Five seconds clears both, and a track that never starts is reported after ten.
    /// </summary>
    public static readonly TimeSpan DefaultPatience = TimeSpan.FromSeconds(5);

    private readonly Action _giveUp;
    private readonly Lock _lock = new();
    private readonly TimeSpan _patience;
    private readonly Action _restart;
    private readonly Timer _timer;
    private bool _isArmed;
    private bool _isDisposed;
    private bool _isFinished;
    private bool _hasRetried;

    public PrerollWatchdog(TimeSpan patience, Action restart, Action giveUp)
    {
        _patience = patience;
        _restart = restart;
        _giveUp = giveUp;
        _timer = new Timer(_ => OnDeadline());
    }

    /// <summary>The pipeline has been asked to start. Does nothing once it has prerolled, or while already waiting.</summary>
    public void Arm()
    {
        lock (_lock)
        {
            if (_isDisposed || _isFinished || _isArmed)
            {
                return;
            }

            _isArmed = true;
            _timer.Change(_patience, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>The pipeline reached PAUSED or PLAYING; the watchdog has nothing more to do.</summary>
    public void Prerolled()
    {
        lock (_lock)
        {
            _isFinished = true;

            // A bus message already being delivered can still arrive after its owner disposed us.
            if (!_isDisposed)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _timer.Dispose();
        }
    }

    private void OnDeadline()
    {
        lock (_lock)
        {
            if (_isDisposed || _isFinished)
            {
                return;
            }

            if (_hasRetried)
            {
                _isFinished = true;
                _giveUp();
                return;
            }

            _hasRetried = true;
            _timer.Change(_patience, Timeout.InfiniteTimeSpan);
            _restart();
        }
    }
}
