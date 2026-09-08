// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Serilog;

namespace Aurena;

// After the Mac wakes, the window can come back with its content laid out into a fraction of the frame, pinned
// top-left, and only dragging a window edge fixes it. Everything Avalonia lays out and renders to is refreshed
// by one callback — the backend's resize notification, reaching WindowBase.HandleResized — so a wake that skips
// that notification leaves both the arranged size and the native render surface (Avalonia.Native sizes it from
// its own _savedLogicalSize x _savedScaling, both saved in that same callback) describing the window as it was
// before the display changed. Dragging an edge works because it is a real resize, which is the only thing that
// makes the backend report again.
//
// This guard makes the window report again on its own. Two things make it do so:
//
//   * the render scaling changing — the upstream path with no resize behind it (TopLevelImpl.ScalingChanged
//     saves the new scaling and invalidates measure, but never re-reads the client size); and
//   * the size Avalonia arranges to disagreeing with the size the platform says the window is.
//
// The second comparison is the one the first version of this guard got wrong: it compared FrameSize against
// ClientSize, and those are two fields written by the same HandleResized call, so they freeze together and
// agree with each other however stale they both are. TopLevel.ClientSize is a cached field; TopLevelImpl
// .ClientSize asks macOS every time it is read. Only across that pair can a notification that never arrived
// show up at all.
//
// Nothing is event-driven, because the fault is a missing event: a wake can hand the window back without
// raising Resized, ScalingChanged or Activated at all. A one-second poll is what covers that, and two native
// size reads a second cost nothing.
internal sealed class ShellWindowSizeGuard
{
    private const double ScalingTolerance = 0.01;
    private const double SizeTolerance = 1.0;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    // The live client size is the whole point of the comparison and the only way to reach it: Avalonia's
    // reference assembly hides the platform interface's members (they are public on the runtime assembly), so
    // there is nothing to bind against at compile time. If a future Avalonia moves the member, the size check
    // turns itself off and the scaling check carries on alone.
    private static readonly PropertyInfo? PlatformClientSize = typeof(ITopLevelImpl).GetProperty(
        "ClientSize",
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

    private readonly Window _window;

    // Everything the platform reports about the window at one moment, against what Avalonia believes at that
    // same moment. Compared by value, so "the same fault, still there" is a plain equality check.
    private readonly record struct Sample(
        Size Arranged,
        Size? Platform,
        double RenderScaling,
        double ScreenScaling);

    // The gap between the size the platform calls the client area and the size Avalonia arranges into it. Zero
    // wherever macOS draws the frame itself; a constant inset when Avalonia draws its own decorations, since
    // Window.HandleResized subtracts it on the way in. Either way it is a constant, so a change in it is the
    // signal, not its value.
    private Size _baselineOffset;
    private bool _hasBaseline;
    private double _lastScaling;
    private Sample? _pendingFault;
    private Sample? _recoveredFault;
    private bool _recovering;

    private ShellWindowSizeGuard(Window window) => _window = window;

    public static void Attach(Window window)
    {
        // The fault is the macOS backend's; every other platform re-reports its client size on its own, so they
        // get no guard rather than a poll that can only ever be a no-op for them.
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        if (PlatformClientSize is null)
        {
            Log.Logger.Warning(
                "Window size guard: Avalonia no longer exposes the platform client size — only scaling changes will be caught");
        }

        var guard = new ShellWindowSizeGuard(window);
        var timer = new DispatcherTimer(PollInterval, DispatcherPriority.Background, (_, _) => guard.Check());
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    // Whether the live platform read is available at all. Pinned by a test, so an Avalonia upgrade that moves
    // the member is caught by the suite rather than by the guard quietly doing half its job.
    internal static bool CanReadPlatformClientSize => PlatformClientSize is not null;

    // The arranged size should track the platform's client size, offset by the constant measured when the two
    // last agreed. A platform size of zero is a window that isn't mapped, which says nothing either way.
    internal static bool IsArrangedSizeStale(Size arranged, Size platformClient, Size baselineOffset)
    {
        if (platformClient.Width <= 0 || platformClient.Height <= 0)
        {
            return false;
        }

        var expected = platformClient - baselineOffset;
        return Math.Abs(arranged.Width - expected.Width) > SizeTolerance
               || Math.Abs(arranged.Height - expected.Height) > SizeTolerance;
    }

    // A window whose scaling no longer matches the screen it is on has missed a notification outright. Screens
    // that report no scaling at all (none attached, or a backend that doesn't know) can't contradict anything.
    internal static bool IsScalingStale(double renderScaling, double screenScaling) =>
        screenScaling > 0 && Math.Abs(renderScaling - screenScaling) > ScalingTolerance;

    // A reflective read on a window the platform is in the middle of tearing down can throw where a direct
    // property access wouldn't. Nothing here is worth taking the dispatcher loop down for: no reading means no
    // opinion this tick.
    private static Size? ReadPlatformClientSize(ITopLevelImpl impl)
    {
        try
        {
            return PlatformClientSize?.GetValue(impl) as Size?;
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private void Check()
    {
        if (_recovering || _window.PlatformImpl is not { } impl)
        {
            return;
        }

        var sample = new Sample(
            _window.ClientSize,
            ReadPlatformClientSize(impl),
            _window.RenderScaling,
            _window.Screens.ScreenFromWindow(_window)?.Scaling ?? 0);

        if (!_hasBaseline)
        {
            // One line a launch, so that a report of the fault comes with the numbers the guard was reading
            // before it — there is no reproducing this on demand.
            Log.Logger.Information(
                "Window size guard watching (arranged {Arranged}, platform {Platform}, scaling {Scaling} against screen {ScreenScaling})",
                sample.Arranged,
                sample.Platform,
                sample.RenderScaling,
                sample.ScreenScaling);
            Rebaseline(sample);
            return;
        }

        // A scaling change is acted on rather than merely checked: it is the notification with no resize behind
        // it, so the surface is stale whether or not the sizes have drifted apart yet.
        if (Math.Abs(sample.RenderScaling - _lastScaling) > ScalingTolerance)
        {
            _lastScaling = sample.RenderScaling;
            Recover(sample, "render scaling changed");
            return;
        }

        if (!IsArrangedSizeStale(sample.Arranged, sample.Platform ?? sample.Arranged, _baselineOffset)
            && !IsScalingStale(sample.RenderScaling, sample.ScreenScaling))
        {
            _pendingFault = null;
            _recoveredFault = null;
            return;
        }

        // Only a fault that is still there, unchanged, a tick later is real: anything mid-flight — a live drag,
        // a window moving between screens — reads differently on each tick and is left alone.
        if (_pendingFault != sample)
        {
            _pendingFault = sample;
            return;
        }

        // A resize already went through this exact state and left it unchanged, so the offset is what the model
        // has wrong, not the window. Adopt it rather than resizing the window once a second forever.
        if (_recoveredFault == sample)
        {
            Log.Logger.Information(
                "Window size guard: a resize left {Arranged} against a platform size of {Platform} — taking that as the new baseline",
                sample.Arranged,
                sample.Platform);
            Rebaseline(sample);
            return;
        }

        Recover(sample, "arranged size no longer matches the platform");
    }

    private void Rebaseline(Sample sample)
    {
        _baselineOffset = (sample.Platform ?? sample.Arranged) - sample.Arranged;
        _lastScaling = sample.RenderScaling;
        _hasBaseline = true;
        _pendingFault = null;
        _recoveredFault = null;
    }

    // Put the window through a real resize, so the backend reports its client size again and everything derived
    // from that notification — the arranged size, the native render surface — is rebuilt from it. One pixel
    // narrower first, because Width/Height only reach the backend when they differ from what it already holds,
    // and the size we are asking for is usually the size it thinks it already is. The intermediate width lasts
    // a single frame.
    private void Recover(Sample sample, string reason)
    {
        _recovering = true;
        _pendingFault = null;
        _recoveredFault = sample;

        var target = (sample.Platform ?? sample.Arranged) - _baselineOffset;
        Log.Logger.Warning(
            "Window size guard: {Reason} (arranged {Arranged}, platform {Platform}, scaling {Scaling} against screen {ScreenScaling}) — resizing to {Target}",
            reason,
            sample.Arranged,
            sample.Platform,
            sample.RenderScaling,
            sample.ScreenScaling,
            target);

        _window.Width = Math.Max(1, target.Width - 1);
        _window.Height = Math.Max(1, target.Height);
        Dispatcher.UIThread.Post(
            () =>
            {
                _window.Width = Math.Max(1, target.Width);
                _window.Height = Math.Max(1, target.Height);
                _recovering = false;
            },
            DispatcherPriority.Background);
    }
}
