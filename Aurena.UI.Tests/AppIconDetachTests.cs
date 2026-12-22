// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Material.Icons;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Xunit;

namespace Aurena.UI.Tests;

// Closing a window detaches its logical tree, and on the way out Avalonia invalidates each element's
// styles — which unsets the Width/Height an AppIcon takes from the per-Size style. That arrives as an
// ordinary property change, so the icon used to rebuild itself (geometry, a new Path, a fresh Foreground
// binding) while being destroyed, once per icon on screen. It is work nothing will ever draw, on the UI
// thread, in the middle of the window teardown the user is waiting on.
public class AppIconDetachTests
{
    [AvaloniaFact]
    public void AnIconBeingDetached_DoesNotRebuildItsContent()
    {
        var (window, icon) = Show();

        var built = icon.Content;
        Assert.NotNull(built);

        // What the close does: take the icon off the tree.
        window.Content = null;

        // Same instance, untouched — not a replacement built during the detach.
        Assert.Same(built, icon.Content);
    }

    [AvaloniaFact]
    public void AnIconIsStillBuiltWhenItIsAttached()
    {
        // The other half of the guard. Properties set before the tree is attached are skipped, so the
        // build has to happen on attach or an icon configured entirely in XAML would never draw.
        var icon = new AppIcon { Kind = MaterialIconKind.Play, Width = 16, Height = 16 };
        var window = new Window { Width = 200, Height = 120, Content = icon };
        window.Show();

        Assert.NotNull(icon.Content);
    }

    [AvaloniaFact]
    public void AnIconReattached_BuildsAgain()
    {
        var (window, icon) = Show();

        window.Content = null;
        window.Content = icon;

        Assert.NotNull(icon.Content);
    }

    private static (Window Window, AppIcon Icon) Show()
    {
        var icon = new AppIcon { Kind = MaterialIconKind.Play, Width = 16, Height = 16 };
        var window = new Window { Width = 200, Height = 120, Content = icon };
        window.Show();
        return (window, icon);
    }
}
