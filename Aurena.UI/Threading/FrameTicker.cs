// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Serilog;

namespace Aurena.UI.Threading;

/// <summary>
///     A source of compositor frames. Abstracted so <see cref="FrameTicker" />'s re-request and
///     fault-guard behaviour is testable without a live <see cref="TopLevel" />.
/// </summary>
internal interface IFrameSource
{
    /// <summary>Request a single callback on the next rendered frame. Single-shot, like the underlying API.</summary>
    void RequestFrame(Action<TimeSpan> callback);
}

/// <summary>
///     Drives a callback from the compositor's frame clock instead of a wall-clock timer.
///     <para>
///         A dispatcher timer beats against the display refresh and backs up behind other UI work: ticks
///         arrive at moments unrelated to the frame about to be drawn, and under load they queue rather
///         than coalesce. A frame-clock tick fires once per <i>rendered</i> frame, so a busy machine
///         produces fewer, still-correct updates rather than a backlog of late ones. The same reasoning is
///         recorded on <c>AnimatedHeightContentControl</c>, which made the equivalent swap for its height
///         animation.
///     </para>
///     <para>
///         <b>Callers must be time-based, not tick-based.</b> The interval is the display's refresh rate
///         and it varies (60 Hz, 120 Hz, dropped frames under load), so anything advancing per tick by a
///         fixed step will run at the wrong speed — and, perversely, slowest exactly when the machine is
///         struggling. Use the elapsed delta between frames, as <c>PlaybackProgressTracker</c> and
///         <c>VuMeterViewModel.Advance</c> do.
///     </para>
///     <para>
///         Requesting frames keeps the compositor rendering, so a ticker is started only while it has
///         something to animate and stopped as soon as it does not — otherwise an idle window never settles.
///     </para>
/// </summary>
internal sealed class FrameTicker : IDisposable
{
    private readonly string _description;
    private readonly Action<TimeSpan> _onFrame;
    private readonly Func<IFrameSource?> _resolveSource;
    private bool _disposed;
    private bool _requested; // a frame is already pending — never queue two for one frame

    public FrameTicker(Func<IFrameSource?> resolveSource, Action<TimeSpan> onFrame, string description)
    {
        _resolveSource = resolveSource;
        _onFrame = onFrame;
        _description = description;
    }

    /// <summary>Whether frames are currently being requested.</summary>
    public bool IsRunning { get; private set; }

    public void Dispose()
    {
        _disposed = true;
        IsRunning = false;
    }

    /// <summary>
    ///     A ticker driven by whichever <see cref="TopLevel" /> the visual is currently in. Resolved per
    ///     request rather than cached, so a control that is reparented (or started before it is attached)
    ///     picks the window up without any attach/detach bookkeeping of its own.
    /// </summary>
    public static FrameTicker ForVisual(Visual host, Action<TimeSpan> onFrame, string description)
        => new(
            () => TopLevel.GetTopLevel(host) is { } topLevel ? new TopLevelFrameSource(topLevel) : null,
            onFrame,
            description);

    public void Start()
    {
        if (IsRunning || _disposed)
        {
            return;
        }

        IsRunning = true;
        RequestNext();
    }

    public void Stop()
    {
        IsRunning = false;
    }

    // Called on attach (and any other point a previously-absent frame source may have appeared) to pick the
    // sequence back up: Start() while detached leaves _running true but unable to request.
    public void EnsureRequested()
    {
        if (IsRunning)
        {
            RequestNext();
        }
    }

    private void RequestNext()
    {
        if (!IsRunning || _disposed || _requested)
        {
            return;
        }

        var source = _resolveSource();
        if (source is null)
        {
            return; // not attached to a window yet — EnsureRequested picks it up on attach
        }

        _requested = true;
        source.RequestFrame(OnFrame);
    }

    private void OnFrame(TimeSpan frameTime)
    {
        _requested = false;

        if (!IsRunning || _disposed)
        {
            return;
        }

        // The callback is guarded and the next frame re-requested regardless, for the same reason
        // ResilientTicker guards its interval: an unguarded frame loop stops permanently the first time the
        // callback throws, freezing whatever it animates until the app is restarted.
        try
        {
            _onFrame(frameTime);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Frame tick '{Description}' callback threw — swallowed to keep the tick alive",
                _description);
        }

        RequestNext();
    }

    private sealed class TopLevelFrameSource(TopLevel topLevel) : IFrameSource
    {
        public void RequestFrame(Action<TimeSpan> callback)
            => topLevel.RequestAnimationFrame(callback);
    }
}