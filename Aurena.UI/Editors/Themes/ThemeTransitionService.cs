// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Aurena.UI.Editors;

/// <summary>
///     Cross-fades a discrete appearance change: freeze a bitmap of each open window's current content into an
///     overlay on top, apply the change underneath it, then simultaneously fade the new content up from zero
///     while the frozen old snapshot fades down — a true cross-fade of old into new. The empty window is never
///     visible (unlike fading the content alone, which reveals the bare window fill — a grey surface on macOS;
///     here the always-opaque window background sits behind both layers). The apply is a synchronous in-place
///     brush mutation, so the old look is frozen before it runs and the new look is painted before it fades in.
/// </summary>
internal sealed class ThemeTransitionService(Func<IEnumerable<Window>> openWindows) : IThemeTransitionService
{
    private static readonly TimeSpan CrossFadeDuration = TimeSpan.FromMilliseconds(650);

    private readonly Func<IEnumerable<Window>> _openWindows = openWindows;

    // A transition already in flight means we apply inline rather than snapshotting again (a skin apply cascades
    // into an accent apply); the outer snapshot already covers the whole change, so this stays a single fade.
    private bool _running;

    // Cross-fades every window the app has open when the change is made.
    public static ThemeTransitionService ForDesktop() =>
        new(() => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows
            : []);

    public void Run(Action apply)
    {
        if (_running || !Dispatcher.UIThread.CheckAccess())
        {
            apply();
            return;
        }

        // Capture the current look before anything changes; if nothing could be snapshotted, skip the fade.
        _probe = System.Diagnostics.Stopwatch.StartNew(); // PROBE
        var snapshots = CaptureSnapshots();
        Probe("captured"); // PROBE
        if (snapshots.Count == 0)
        {
            apply();
            return;
        }

        _running = true;
        _ = RunAsync(apply, snapshots);
    }

    private async Task RunAsync(Action apply, IReadOnlyList<Snapshot> snapshots)
    {
        try
        {
            // Hide the live content behind the frozen snapshots, swap the appearance underneath (instant,
            // in-place), let it paint one frame, then fade the new content up as the old snapshot fades down.
            //
            // The app-wide style gives every control its own opacity transition. Left on the content, it turns
            // each opacity set here into a second fade that fights the cross-fade, so the content is taken off
            // it for the duration (the snapshot never has it — see TryCapture).
            foreach (var snapshot in snapshots)
            {
                snapshot.Content.Transitions = null;
                snapshot.Content.Opacity = 0.0;
            }

            apply();
            Probe("applied"); // PROBE
            TopLevel.GetTopLevel(snapshots[0].Content)?.RequestAnimationFrame(_ => Probe("first frame after apply")); // PROBE
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Probe("background wait done, fade starting"); // PROBE
            var first = true; // PROBE
            snapshots[0].Image.PropertyChanged += (_, e) => // PROBE
            { // PROBE
                if (e.Property == Visual.OpacityProperty && first && snapshots[0].Image.Opacity < 0.99) { first = false; Probe($"snapshot visibly fading ({snapshots[0].Image.Opacity:F3})"); } // PROBE
            }; // PROBE
            await CrossFadeAsync(snapshots);
            Probe("fade done"); // PROBE
        }
        finally
        {
            foreach (var snapshot in snapshots)
            {
                snapshot.Content.Opacity = 1.0;
                snapshot.Content.ClearValue(Animatable.TransitionsProperty);
                snapshot.Dispose();
            }

            _running = false;
        }
    }

    private static System.Diagnostics.Stopwatch _probe = new(); // PROBE

    private static void Probe(string step) => // PROBE
        File.AppendAllText("/private/tmp/claude-501/-Users-damien-AzureProjects-aurena-build-scripts-macos/25509215-8a3f-41d9-bee2-0b571e6173d5/scratchpad/theme-timing.log", $"{DateTime.Now:HH:mm:ss.fff} {_probe.ElapsedMilliseconds,5} ms  {step}\n"); // PROBE

    private static async Task CrossFadeAsync(IReadOnlyList<Snapshot> snapshots)
    {
        var animations = new Task[snapshots.Count * 2];
        for (var i = 0; i < snapshots.Count; i++)
        {
            // New content up from 0, old snapshot down from 1 — run together for a genuine cross-fade.
            animations[i * 2] = Fade(snapshots[i].Content, 0.0, 1.0);
            animations[i * 2 + 1] = Fade(snapshots[i].Image, 1.0, 0.0);
        }

        await Task.WhenAll(animations);
    }

    private static Task Fade(Visual target, double from, double to)
    {
        var animation = new Animation
        {
            Duration = CrossFadeDuration,
            Easing = new CubicEaseInOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, from)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, to)
                    }
                }
            }
        };
        return animation.RunAsync(target, CancellationToken.None);
    }

    private List<Snapshot> CaptureSnapshots()
    {
        var snapshots = new List<Snapshot>();
        foreach (var window in _openWindows())
        {
            if (window is { IsVisible: true, Content: Control content }
                && Snapshot.TryCapture(window, content) is { } snapshot)
            {
                snapshots.Add(snapshot);
            }
        }

        return snapshots;
    }

    // One window's frozen content: a render-to-bitmap of its live content, laid over it in the overlay layer.
    private sealed class Snapshot : IDisposable
    {
        private readonly RenderTargetBitmap _bitmap;
        private readonly OverlayLayer _layer;

        private Snapshot(OverlayLayer layer, Control image, RenderTargetBitmap bitmap, Control content)
        {
            _layer = layer;
            Image = image;
            _bitmap = bitmap;
            Content = content;
        }

        // The live content the snapshot was taken of — faded up from zero as the snapshot fades out.
        public Control Content { get; }

        public Control Image { get; }

        public void Dispose()
        {
            _layer.Children.Remove(Image);
            _bitmap.Dispose();
        }

        public static Snapshot? TryCapture(Window window, Control content)
        {
            var size = window.ClientSize;
            if (size.Width <= 0 || size.Height <= 0 || OverlayLayer.GetOverlayLayer(window) is not { } layer)
            {
                return null;
            }

            try
            {
                // Render the whole window — its Background (a skin's tiled texture lives there, behind the
                // content) plus the content, at their true positions — in one pass. Compositing the content
                // alone leaves the backdrop out, so it snaps while only the content cross-fades.
                //
                // Capture at the physical pixel resolution (DIP × scale) so the frozen frame is crisp on HiDPI.
                // Presenting the bitmap through an Image is unreliable in the overlay layer — it sizes the Image
                // from the bitmap's *pixel* count, so a HiDPI buffer shows at scale× size. Instead paint the
                // bitmap as the Background of a plain Border sized in DIP (the client size): the Border sizes
                // normally and the ImageBrush samples the full-resolution bitmap into it — correct size and crisp.
                var scaling = window.RenderScaling;
                var pixelSize = new PixelSize(
                    Math.Max(1, (int)Math.Ceiling(size.Width * scaling)),
                    Math.Max(1, (int)Math.Ceiling(size.Height * scaling)));
                var bitmap = new RenderTargetBitmap(pixelSize, new Vector(96 * scaling, 96 * scaling));
                bitmap.Render(window);

                var image = new Border
                {
                    Width = size.Width,
                    Height = size.Height,
                    IsHitTestVisible = false,
                    // Off the app-wide opacity transition, so the cross-fade's animation is the only thing
                    // moving it.
                    Transitions = null,
                    Background = new ImageBrush
                    {
                        Source = bitmap,
                        Stretch = Stretch.Fill
                    }
                };

                // The overlay layer's origin isn't the window's client origin (chrome insets it), so pin the
                // snapshot to where the client area actually sits — otherwise it pops off-position at the start.
                if (window.TranslatePoint(default, layer) is { } offset)
                {
                    Canvas.SetLeft(image, offset.X);
                    Canvas.SetTop(image, offset.Y);
                }

                layer.Children.Add(image);
                return new Snapshot(layer, image, bitmap, content);
            }
            catch
            {
                // A platform that can't render-to-bitmap just gets no fade; the caller still applies the change.
                return null;
            }
        }
    }
}