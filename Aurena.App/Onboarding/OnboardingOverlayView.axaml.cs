// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.ComponentModel;
using Aurena.UI.Common;
using Aurena.UI.Onboarding;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;

namespace Aurena.Onboarding;

// The tour overlay's view. It owns three view-concerns the VM can't: reaching the window's StorageProvider to
// pick a folder; the spotlight geometry (a dim scrim with a hole punched over the anchored control, with the
// card placed beside it); and the between-step dissolve — snapshot the outgoing card, hide + reposition the
// live card, then play "erode old out → materialise new in" on the full-canvas PART_Glass so the two never
// overlap and can differ in size/position.
internal partial class OnboardingOverlayView : UserControl
{
    // How far the spotlight hole and the card sit outside / away from the anchored control.
    private const double SpotlightPadding = 8;
    private const double CardGap = 14;
    private const double EdgeMargin = 12;

    // How far off-canvas the card is parked while it is captured. RenderTargetBitmap renders a control's own
    // visual regardless of its canvas position, so capturing off-screen means the card can never flash into
    // view at a spot the glass isn't covering (the "new panel drawn before the dissolve" artifact) — while the
    // snapshot still comes out fully opaque.
    private const double OffscreenPark = -100_000;

    // Each half of the out-then-in dissolve.
    private static readonly TimeSpan PhaseDuration = TimeSpan.FromMilliseconds(300);

    private OnboardingOverlayViewModel? _boundModel;

    // The step currently shown; -1 before the tour's first step. Guards the first step (no dissolve into it)
    // and identifies a real step change to animate.
    private int _shownStep = -1;

    // Bumped on each transition so a superseding one (rapid Next) makes the older bail.
    private int _transitionToken;

    public OnboardingOverlayView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        // A window resize (or the overlay first becoming visible) relays out the anchors, so the spotlight
        // must be recomputed against their new positions.
        SizeChanged += (_, _) => Recompute();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundModel is not null)
        {
            _boundModel.PropertyChanged -= OnModelPropertyChanged;
            _boundModel.ChooseFolderRequested = null;
            _boundModel.ConfirmSkipRequested = null;
        }

        _boundModel = DataContext as OnboardingOverlayViewModel;
        if (_boundModel is null)
        {
            return;
        }

        // The tour reaches the window's picker the same way the Media Pools editor does.
        _boundModel.ChooseFolderRequested = PickFolderAsync;
        _boundModel.ConfirmSkipRequested = ConfirmSkipAsync;
        _boundModel.PropertyChanged += OnModelPropertyChanged;
        Recompute();
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OnboardingOverlayViewModel.IsActive))
        {
            // Start and finish use the same dissolve as steps: the first card materialises in (while the scrim
            // dim eases in), and on finish the last card erodes out (while the dim eases out).
            _ = _boundModel is { IsActive: true } ? StartAsync() : FinishAsync();
            return;
        }

        if (e.PropertyName != nameof(OnboardingOverlayViewModel.StepNumber) || _boundModel is not { IsActive: true })
        {
            return;
        }

        var step = _boundModel.StepNumber;
        if (_shownStep < 0)
        {
            // The first step is materialised by StartAsync (kicked from IsActive); just record it here.
            _shownStep = step;
            return;
        }

        _shownStep = step;
        _ = TransitionAsync();
    }

    // Fade the dim in and materialise the first card. IsActive flips before the first step is set, so wait a
    // beat for CurrentStep to bind and lay out before snapshotting the card.
    private async Task StartAsync()
    {
        var token = ++_transitionToken;
        PART_Root.IsVisible = true; // show the overlay for the tour (hidden again by FinishAsync)
        PART_CardHost.Opacity = 0;
        PART_Scrim.Opacity = 1;
        Recompute();

        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        if (token != _transitionToken || _boundModel is not { IsActive: true })
        {
            return;
        }

        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            PART_CardHost.Opacity = 1;
            return;
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        PART_Glass.Width = size.Width;
        PART_Glass.Height = size.Height;

        Recompute();
        ArrangeCard(size);
        var rect = CardRect();
        PART_CardHost.Opacity = 0;
        var snapshot = CaptureCard(scale);
        if (snapshot is null)
        {
            PART_CardHost.Opacity = 1;
            return;
        }

        // Card stays hidden while the glass materialises it (Progress 1 → 0), then hand back.
        PART_Glass.Set(snapshot, rect, scale, 1d);
        await PART_Glass.AnimateAsync(0d, PhaseDuration);
        if (token != _transitionToken)
        {
            return;
        }

        HandoffToCard(token);
    }

    // Erode the last card out and fade the dim out as the tour ends.
    private async Task FinishAsync()
    {
        var token = ++_transitionToken;
        _shownStep = -1;
        PART_Scrim.Opacity = 0;

        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            PART_Glass.Clear();
            PART_Root.IsVisible = false;
            return;
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        PART_Glass.Width = size.Width;
        PART_Glass.Height = size.Height;

        var rect = CardRect();
        var snapshot = CaptureCard(scale);
        PART_CardHost.Opacity = 0;

        if (snapshot is not null)
        {
            PART_Glass.Set(snapshot, rect, scale, 0d);
            await PART_Glass.AnimateAsync(1d, PhaseDuration);
        }

        // A superseding transition (a re-activated tour) owns visibility now — don't hide out from under it.
        if (token != _transitionToken)
        {
            return;
        }

        PART_Glass.Clear();
        PART_Root.IsVisible = false;
    }

    // Hand back from the glass to the live card in a single frame: reveal the card and clear the glass together.
    // The dissolve-in already ended with the glass showing the full card (Progress 0, held by FillMode.Forward),
    // so this swaps between two identical images — no fade, hence no frame where both the glass and the card draw
    // their (translucent) borders at once, which is what read as a bright-border flash.
    private void HandoffToCard(int token)
    {
        if (token != _transitionToken)
        {
            return;
        }

        PART_CardHost.Opacity = 1;
        PART_Glass.Clear();
    }

    // Snapshot the outgoing card (still shown at this point), hide it, let the new step bind + lay out,
    // reposition, snapshot the incoming card, then dissolve the old out and the new in on the glass layer.
    private async Task TransitionAsync()
    {
        var token = ++_transitionToken;
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            Recompute();
            return;
        }

        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        PART_Glass.Width = size.Width;
        PART_Glass.Height = size.Height;

        // The card still shows the outgoing step (StepNumber changes before CurrentStep). Snapshot it, cover it
        // with the glass (full), then hide the live card — the glass leaves no gap.
        var oldRect = CardRect();
        var oldSnapshot = CaptureCard(scale);
        if (oldSnapshot is null)
        {
            Recompute();
            return;
        }

        PART_Glass.Set(oldSnapshot, oldRect, scale, 0d);
        PART_CardHost.Opacity = 0;

        // Let the CurrentStep binding apply and lay out the new content while the live card is hidden.
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        if (token != _transitionToken)
        {
            return;
        }

        // Reposition/resize the hidden card and move the spotlight to the new step, then snapshot it. The
        // capture parks the card off-screen, so moving it to the new position here can't flash it into view
        // (the glass still covers only the old position at this point).
        Recompute();
        ArrangeCard(size);
        var newRect = CardRect();
        var newSnapshot = CaptureCard(scale);

        // Erode the old card away, then materialise the new one.
        await PART_Glass.AnimateAsync(1d, PhaseDuration);
        if (token != _transitionToken)
        {
            // Drop the unused snapshot for the GC; never Dispose an SKImage the render thread might hold.
            return;
        }

        if (newSnapshot is not null)
        {
            PART_Glass.Set(newSnapshot, newRect, scale, 1d);
            await PART_Glass.AnimateAsync(0d, PhaseDuration);
        }

        if (token != _transitionToken)
        {
            return;
        }

        HandoffToCard(token);
    }

    private Rect CardRect()
    {
        var x = Canvas.GetLeft(PART_CardHost);
        var y = Canvas.GetTop(PART_CardHost);
        return new Rect(
            double.IsNaN(x) ? 0 : x, double.IsNaN(y) ? 0 : y,
            PART_CardHost.Bounds.Width, PART_CardHost.Bounds.Height);
    }

    // Force a synchronous measure+arrange so the card's Bounds reflect the new step before we snapshot it,
    // rather than waiting for the next layout pass.
    private void ArrangeCard(Size size)
    {
        PART_CardHost.Measure(size);
        var desired = PART_CardHost.DesiredSize;
        var x = Canvas.GetLeft(PART_CardHost);
        var y = Canvas.GetTop(PART_CardHost);
        PART_CardHost.Arrange(new Rect(
            double.IsNaN(x) ? 0 : x, double.IsNaN(y) ? 0 : y, desired.Width, desired.Height));
    }

    private SKImage? CaptureCard(double scale)
    {
        var width = PART_CardHost.Bounds.Width;
        var height = PART_CardHost.Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        // Park off-screen and force opacity 1 for the snapshot (RenderTargetBitmap honours the source opacity),
        // then restore both. The card stays hidden on-screen throughout — parked, not merely transparent.
        var left = Canvas.GetLeft(PART_CardHost);
        var top = Canvas.GetTop(PART_CardHost);
        var opacity = PART_CardHost.Opacity;
        Canvas.SetLeft(PART_CardHost, OffscreenPark);
        PART_CardHost.Opacity = 1;

        // Round (not ceil) to the card's true device footprint: an extra fractional column/row would scale the
        // snapshot slightly versus the live card and soften its text.
        var pixelSize = new PixelSize(
            Math.Max(1, (int)Math.Round(width * scale)),
            Math.Max(1, (int)Math.Round(height * scale)));

        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96 * scale, 96 * scale));
        rtb.Render(PART_CardHost);

        PART_CardHost.Opacity = opacity;
        Canvas.SetLeft(PART_CardHost, left);
        Canvas.SetTop(PART_CardHost, top);

        using var stream = new MemoryStream();
        rtb.Save(stream, PngBitmapEncoderOptions.Default);
        return SKImage.FromEncodedData(stream.ToArray());
    }

    private async Task<string?> PickFolderAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return null;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose your music folder",
            AllowMultiple = false
        });

        return folders.Count >= 1 ? folders[0].Path.LocalPath : null;
    }

    // Guard against a mis-click on Skip dismissing the first-run tour for good: confirm before ending it.
    private Task<bool> ConfirmSkipAsync()
        => MessageDialog.ShowConfirmAsync(
            this,
            "Skip the tour?",
            "You can always add your music later from Settings, but the guided setup won't show again.");

    private void Recompute()
    {
        if (_boundModel is not { IsActive: true })
        {
            return;
        }

        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            // Not laid out yet (the overlay was collapsed); SizeChanged will fire once it is, and re-run this.
            return;
        }

        PART_Scrim.Width = size.Width;
        PART_Scrim.Height = size.Height;

        var spotlight = ResolveSpotlight(_boundModel.CurrentAnchorKey, size);
        PART_Scrim.Data = BuildScrim(size, spotlight);
        PositionCard(spotlight, size);
    }

    // The window-space rectangle to spotlight for the current anchor key, or null for a centred card with no
    // hole (an empty key, or an anchor that isn't currently on screen).
    private Rect? ResolveSpotlight(string key, Size size)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var target = OnboardingAnchors.Resolve(key);
        if (target is not { IsVisible: true })
        {
            return null;
        }

        var transform = target.TransformToVisual(this);
        if (transform is not { } matrix)
        {
            return null;
        }

        var topLeft = matrix.Transform(new Point(0, 0));
        var rect = new Rect(topLeft, target.Bounds.Size).Inflate(SpotlightPadding);
        var clamped = rect.Intersect(new Rect(size));
        return clamped.Width <= 0 || clamped.Height <= 0 ? null : clamped;
    }

    private static Geometry BuildScrim(Size size, Rect? spotlight)
    {
        var full = new RectangleGeometry(new Rect(size));
        if (spotlight is not { } hole)
        {
            return full;
        }

        // EvenOdd: the inner rounded rectangle is subtracted from the full-window rectangle, leaving the
        // spotlight clear.
        var group = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd
        };
        group.Children.Add(full);
        group.Children.Add(BuildRoundedRect(hole, 8));
        return group;
    }

    private static Geometry BuildRoundedRect(Rect r, double radius)
    {
        var rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(new Point(r.Left + rad, r.Top));
        ctx.LineTo(new Point(r.Right - rad, r.Top));
        ctx.ArcTo(new Point(r.Right, r.Top + rad), new Size(rad, rad), 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(r.Right, r.Bottom - rad));
        ctx.ArcTo(new Point(r.Right - rad, r.Bottom), new Size(rad, rad), 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(r.Left + rad, r.Bottom));
        ctx.ArcTo(new Point(r.Left, r.Bottom - rad), new Size(rad, rad), 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(r.Left, r.Top + rad));
        ctx.ArcTo(new Point(r.Left + rad, r.Top), new Size(rad, rad), 0, false, SweepDirection.Clockwise);
        ctx.EndFigure(true);
        return geometry;
    }

    private void PositionCard(Rect? spotlight, Size size)
    {
        PART_CardHost.Measure(size);
        var card = PART_CardHost.DesiredSize;

        double left, top;
        if (spotlight is { } s)
        {
            left = Math.Clamp(
                s.Center.X - card.Width / 2, EdgeMargin, Math.Max(EdgeMargin, size.Width - card.Width - EdgeMargin));
            // Prefer below the spotlight; fall back above when there isn't room.
            top = s.Bottom + CardGap + card.Height <= size.Height
                ? s.Bottom + CardGap
                : Math.Max(EdgeMargin, s.Top - CardGap - card.Height);
        }
        else
        {
            left = Math.Max(EdgeMargin, (size.Width - card.Width) / 2);
            top = Math.Max(EdgeMargin, (size.Height - card.Height) / 2);
        }

        // Snap the card to the device-pixel grid: a fractional DIP position renders the live card (and the
        // captured snapshot) with sub-pixel-offset text, so aligning both to whole device pixels keeps the
        // text crisp and makes the snapshot line up exactly with the live card at the hand-off.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        Canvas.SetLeft(PART_CardHost, SnapToPixel(left, scale));
        Canvas.SetTop(PART_CardHost, SnapToPixel(top, scale));
    }

    private static double SnapToPixel(double dip, double scale)
        => Math.Round(dip * scale) / scale;
}