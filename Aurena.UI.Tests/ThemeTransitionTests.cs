// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Xunit;

namespace Aurena.UI.Tests;

// Whether a theme change cross-fades cleanly from the old look to the new one.
public class ThemeTransitionTests
{
    [AvaloniaFact]
    public void ACrossFade_IsTheOnlyThingMovingEitherLayer()
    {
        // The flash. The app-wide style gives every control an opacity transition; left on the window content,
        // each opacity the cross-fade set became a second fade fighting its animation — the content was
        // dragged back down mid-fade and the old look showed through. Every value each layer passes through
        // is recorded, because the fight lasts a few frames and a reading taken once it settles misses it.
        //
        // Only the start of the fade is asserted: the headless clock barely advances an Animation (a 200 ms one
        // was still unfinished after three seconds), so the end of the fade cannot be waited for here.
        var content = new Border { Background = Brushes.Red };
        var window = new Window { Content = content, Width = 400, Height = 300 };
        try
        {
            window.Show();
            Advance(TimeSpan.FromMilliseconds(50));

            var contentOpacities = new List<double>();
            content.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.OpacityProperty)
                {
                    contentOpacities.Add(content.Opacity);
                }
            };

            new ThemeTransitionService(() => [window]).Run(() => content.Background = Brushes.Blue);

            var snapshot = Assert.Single(OverlayLayer.GetOverlayLayer(window)!.Children);
            var snapshotOpacities = new List<double> { snapshot.Opacity };
            snapshot.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.OpacityProperty)
                {
                    snapshotOpacities.Add(snapshot.Opacity);
                }
            };

            Advance(TimeSpan.FromMilliseconds(300));

            Assert.Equal(0.0, contentOpacities[0], 3);
            AssertNeverReverses(snapshotOpacities, falling: true, "old snapshot");
            AssertNeverReverses(contentOpacities, falling: false, "new content");
        }
        finally
        {
            window.Close();
        }
    }

    // A fade only ever moves one way; a step back the other way is a second fade fighting it.
    private static void AssertNeverReverses(IReadOnlyList<double> values, bool falling, string layer)
    {
        for (var i = 1; i < values.Count; i++)
        {
            var step = values[i] - values[i - 1];
            Assert.True(
                falling ? step <= 0.001 : step >= -0.001,
                $"The {layer} went from {values[i - 1]:F3} to {values[i]:F3} part-way through the cross-fade "
                + $"(all values: {string.Join(", ", values.Select(v => v.ToString("F3")))}).");
        }
    }

    // Real time, not a frame count — see FadeTests.Advance.
    private static void Advance(TimeSpan duration)
    {
        var deadline = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < deadline)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(8);
        }

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
