// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
// top-left, and only dragging a window edge fixes it. Everything Avalonia lays out to is refreshed by one
// callback — the backend's resize notification, reaching WindowBase.HandleResized — so a wake that skips that
// notification leaves the arranged size describing the window as it was before. Dragging an edge works because
// it is a real resize, which is the only thing that makes the backend report again.
//
// The guard performs that resize instead of the user, and the one thing it may never do is perform it when the
// window is fine. Two earlier versions each got that wrong in their own way, so the rules here are narrow on
// purpose:
//
//   * The evidence is Avalonia's cached ClientSize disagreeing with the size the platform reports right now.
//     Those are the only two values in the window that can disagree: FrameSize and ClientSize are both written
//     by the same HandleResized call, so they freeze together and always agree, whatever they are frozen at.
//   * Nothing is compared across units. RenderScaling is the backing scale (2 on Retina); a macOS Screen
//     reports the desktop scale, which is always 1 (Avalonia.Native's DesktopScaling is a literal 1.0). Reading
//     those as the same quantity is what made a previous version resize the window every two seconds all day.
//     Scaling is now only ever compared with itself, one tick against the last.
//   * It acts only on a plain, unlocked window, and it gets one attempt. A resize that leaves the same
//     complaint standing means the model is wrong rather than the window, so the guard switches itself off for
//     the session instead of trying again.
//
// The resize goes through the platform directly rather than through Width/Height, so it cannot disturb the
// sizing the app itself has set — the compact mode locks a height and sets an explicit width, and a guard
// writing Width/Height on top of that is what collapsed the shell on every mode change.
internal sealed class ShellWindowSizeGuard
{
    private const double ScalingTolerance = 0.01;
    private const double SizeTolerance = 1.0;

    // How long the same disagreement has to stand before it counts. Anything in flight — a mode change, a live
    // drag, a fullscreen transition — reads differently from one tick to the next and never gets here.
    private const int TicksBeforeActing = 3;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    // Avalonia's reference assembly hides the platform interface's members (they are public on the runtime
    // assembly), so the live client size and the resize that answers it are both reached by reflection. Missing
    // either one leaves the guard inert rather than half-working.
    private static readonly PropertyInfo? PlatformClientSize = typeof(ITopLevelImpl).GetProperty(
        "ClientSize",
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly MethodInfo? PlatformResize = typeof(IWindowImpl).GetMethod(
        "Resize",
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
        [typeof(Size), typeof(WindowResizeReason)]);

    private readonly Window _window;

    // What the platform says about the window, against what Avalonia believes, at one moment. Compared by
    // value, so "the same complaint, still standing" is a plain equality check.
    private readonly record struct Sample(Size Arranged, Size Platform, double RenderScaling);

    // The gap between the size the platform calls the client area and the size Avalonia arranges into it,
    // measured once. Zero wherever the platform draws the frame itself, which is every macOS window Aurena
    // opens; a constant inset if Avalonia ever draws its own, since Window.HandleResized subtracts it on the
    // way in. Either way it is a constant, so the change in it is the signal, never the value.
    private Size _baselineOffset;
    private bool _disabled;
    private bool _hasBaseline;
    private double _lastScaling;
    private Sample? _pendingFault;
    private int _pendingTicks;
    private bool _recovering;
    private Sample? _resizedFault;

    private ShellWindowSizeGuard(Window window) => _window = window;

    public static void Attach(Window window)
    {
        // The fault is the macOS backend's; every other platform re-reports its client size on its own, so they
        // get no guard rather than a poll that can only ever be a no-op for them.
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        if (!IsSupported)
        {
            Log.Logger.Warning(
                "Window size guard: Avalonia no longer exposes the platform window's size or resize — not watching");
            return;
        }

        var guard = new ShellWindowSizeGuard(window);
        var timer = new DispatcherTimer(PollInterval, DispatcherPriority.Background, (_, _) => guard.Check());
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    // Whether the platform calls the guard needs are both still there. Pinned by a test, so an Avalonia upgrade
    // that moves either one is caught by the suite rather than by the guard quietly doing nothing.
    internal static bool IsSupported => PlatformClientSize is not null && PlatformResize is not null;

    // The arranged size should track the platform's client size, offset by the constant measured when the two
    // were first seen together. A platform size of zero is a window that isn't mapped, which says nothing.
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

    // The whole verdict, in one place and with no state behind it: what — if anything — is wrong with the
    // window this tick. Null is the answer for a healthy window, and for any window being sized by something
    // else. The version that resized the shell 14,340 times in a day would have been caught here by a single
    // case: a Retina window (backing scale 2) whose sizes agree is quiet.
    internal static string? Diagnose(
        Size arranged,
        Size platformClient,
        Size baselineOffset,
        double renderScaling,
        double lastScaling,
        WindowState state,
        double minHeight,
        double maxHeight)
    {
        if (IsWindowSizedByAnother(state, minHeight, maxHeight))
        {
            return null;
        }

        // A scaling change counts on its own: it is the one upstream path with no resize behind it
        // (TopLevelImpl.ScalingChanged saves the new scaling and invalidates measure, but never re-reads the
        // client size), so the window is stale whether or not the sizes have drifted apart yet. Like every
        // other fault it then has to stand still for three ticks, which is what keeps a resize out of the
        // middle of a fullscreen transition, where the state can still read as Normal for a frame.
        if (Math.Abs(renderScaling - lastScaling) > ScalingTolerance)
        {
            return "render scaling changed";
        }

        return IsArrangedSizeStale(arranged, platformClient, baselineOffset)
            ? "arranged size no longer matches the platform"
            : null;
    }

    // A window the app is holding at a size of its own — the compact mode locks min and max height together —
    // is being sized deliberately, and a resize from here would fight it. Fullscreen and maximised are the
    // platform's to size, and both change size in ways that are not this fault.
    internal static bool IsWindowSizedByAnother(WindowState state, double minHeight, double maxHeight) =>
        state != WindowState.Normal || (minHeight > 0 && Math.Abs(maxHeight - minHeight) < SizeTolerance);

    private static Size? ReadPlatformClientSize(ITopLevelImpl impl)
    {
        // A reflective read on a window the platform is tearing down can throw where a direct property access
        // wouldn't. No reading means no opinion this tick; it is not worth a dispatcher-loop crash.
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
        if (_disabled || _recovering || _window.PlatformImpl is not { } impl)
        {
            return;
        }

        if (ReadPlatformClientSize(impl) is not { } platform)
        {
            return;
        }

        var sample = new Sample(_window.ClientSize, platform, _window.RenderScaling);
        if (!_hasBaseline)
        {
            // One line a launch, so a report of the fault arrives with the numbers the guard was reading before
            // it — there is no reproducing this on demand.
            Log.Logger.Information(
                "Window size guard watching (arranged {Arranged}, platform {Platform}, scaling {Scaling})",
                sample.Arranged,
                sample.Platform,
                sample.RenderScaling);
            _baselineOffset = sample.Platform - sample.Arranged;
            _lastScaling = sample.RenderScaling;
            _hasBaseline = true;
            return;
        }

        // A window being sized by the app or the platform is left entirely alone — including its scaling, which
        // is only ever compared with the last value the guard itself accepted.
        if (IsWindowSizedByAnother(_window.WindowState, _window.MinHeight, _window.MaxHeight))
        {
            _lastScaling = sample.RenderScaling;
            Forget();
            return;
        }

        var fault = Diagnose(
            sample.Arranged,
            sample.Platform,
            _baselineOffset,
            sample.RenderScaling,
            _lastScaling,
            _window.WindowState,
            _window.MinHeight,
            _window.MaxHeight);

        if (fault is null)
        {
            Forget();
            return;
        }

        if (_pendingFault != sample)
        {
            _pendingFault = sample;
            _pendingTicks = 1;
            return;
        }

        if (++_pendingTicks < TicksBeforeActing)
        {
            return;
        }

        // A resize has already been through this exact state and left the complaint standing, so it is the
        // guard's reading that is wrong, not the window. Stop, rather than resize the window forever.
        if (_resizedFault == sample)
        {
            _disabled = true;
            Log.Logger.Warning(
                "Window size guard: a resize left arranged {Arranged} against a platform size of {Platform} — standing down for this session",
                sample.Arranged,
                sample.Platform);
            return;
        }

        _lastScaling = sample.RenderScaling;
        Resize(sample, fault);
    }

    private void Forget()
    {
        _pendingFault = null;
        _pendingTicks = 0;
        _resizedFault = null;
    }

    // Ask the platform for a resize, so the backend reports its client size again and the arranged size is
    // rebuilt from that notification. One pixel narrower first, because a resize to the size the backend
    // already holds is not a resize at all; the intermediate width lasts a single frame. It goes to the
    // platform rather than to Width/Height so that nothing the app has set on the window is disturbed.
    private void Resize(Sample sample, string reason)
    {
        _recovering = true;
        _pendingFault = null;
        _pendingTicks = 0;
        _resizedFault = sample;

        Log.Logger.Warning(
            "Window size guard: {Reason} (arranged {Arranged}, platform {Platform}, scaling {Scaling}) — resizing",
            reason,
            sample.Arranged,
            sample.Platform,
            sample.RenderScaling);

        var target = sample.Platform;
        ResizePlatform(new Size(Math.Max(1, target.Width - 1), target.Height));
        Dispatcher.UIThread.Post(
            () =>
            {
                ResizePlatform(target);
                _recovering = false;
            },
            DispatcherPriority.Background);
    }

    private void ResizePlatform(Size size)
    {
        if (_window.PlatformImpl is not { } impl)
        {
            return;
        }

        try
        {
            PlatformResize?.Invoke(impl, [size, WindowResizeReason.Application]);
        }
        catch (TargetInvocationException e)
        {
            _disabled = true;
            Log.Logger.Warning(e, "Window size guard: the platform refused a resize — standing down for this session");
        }
    }
}
