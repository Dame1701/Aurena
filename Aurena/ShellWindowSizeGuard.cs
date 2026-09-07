// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Serilog;

namespace Aurena;

// After the Mac wakes, macOS can hand the window back with a client area that no longer matches its frame: the
// title bar keeps its real size while the content lays out to a fraction of it, pinned top-left. Avalonia only
// refreshes the size it arranges to when the backend reports a resize (TopLevel.HandleResized), so nothing
// recovers on its own — dragging the window edge is what fixes it, because that is what makes the backend report
// the client size again.
//
// This guard performs that resize instead of the user. It samples the frame/client relationship whenever the
// window is resized, rescaled or activated: a sample where the two agree becomes the baseline, and one where the
// client has collapsed inside an unchanged frame is resized back through the platform. Checks are deferred to a
// background dispatcher tick, so a frame size that lags the client size mid-drag never reads as a collapse.
internal sealed class ShellWindowSizeGuard
{
    // The observed failure halves both axes, so only a gross shrink counts: anything above this fraction of the
    // expected client size is an ordinary decoration change (a title bar coming or going, fullscreen) and is
    // left alone.
    private const double HealthyClientFraction = 0.9;

    private readonly Window _window;

    private bool _checkQueued;
    private Size _decoration;
    private bool _hasBaseline;
    private Size _healthyClient;
    private bool _recovering;

    private ShellWindowSizeGuard(Window window) => _window = window;

    public static void Attach(Window window)
    {
        // The fault is the macOS backend's; every other platform re-reports its client size on its own, so they
        // get no guard rather than a check that can only ever be a no-op for them.
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var guard = new ShellWindowSizeGuard(window);
        window.Resized += (_, _) => guard.QueueCheck();
        window.ScalingChanged += (_, _) => guard.QueueCheck();
        window.Activated += (_, _) => guard.QueueCheck();
        guard.QueueCheck();
    }

    // The client area should fill the frame less the decoration measured while the two agreed. A frame with no
    // room left in it (a window not yet mapped) can't say anything either way, so it reads as healthy.
    internal static bool IsClientCollapsed(Size frame, Size client, Size decoration)
    {
        var expectedWidth = frame.Width - decoration.Width;
        var expectedHeight = frame.Height - decoration.Height;
        if (expectedWidth <= 0 || expectedHeight <= 0)
        {
            return false;
        }

        return client.Width < expectedWidth * HealthyClientFraction
               || client.Height < expectedHeight * HealthyClientFraction;
    }

    private void QueueCheck()
    {
        if (_checkQueued || _recovering)
        {
            return;
        }

        _checkQueued = true;
        Dispatcher.UIThread.Post(Check, DispatcherPriority.Background);
    }

    private void Check()
    {
        _checkQueued = false;

        // FrameSize is re-read from the platform on every resize notification (WindowBase.HandleResized), so it
        // and ClientSize describe the same moment; it is null only before the window is mapped.
        if (_window.FrameSize is not { } frame)
        {
            return;
        }

        var client = _window.ClientSize;
        if (_hasBaseline && IsClientCollapsed(frame, client, _decoration))
        {
            Recover(frame, client);
            return;
        }

        _decoration = frame - client;
        _healthyClient = client;
        _hasBaseline = true;
    }

    // Put the last healthy client size back, one pixel narrower first so the platform always sees a real change:
    // Width/Height only reach the backend when they differ from the size it believes it already has, and a
    // collapse can leave either side holding the right number. The intermediate width lasts a single frame.
    private void Recover(Size frame, Size client)
    {
        _recovering = true;
        Log.Logger.Warning(
            "Window client area collapsed inside its frame (frame {Frame}, client {Client}) — restoring {Healthy}",
            frame,
            client,
            _healthyClient);

        _window.Width = Math.Max(1, _healthyClient.Width - 1);
        Dispatcher.UIThread.Post(
            () =>
            {
                _window.Width = _healthyClient.Width;
                _window.Height = _healthyClient.Height;
                _recovering = false;
                QueueCheck();
            },
            DispatcherPriority.Background);
    }
}
