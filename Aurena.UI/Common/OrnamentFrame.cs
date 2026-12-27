// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.UI.Common;

/// <summary>
///     A panel frame whose border is an <see cref="OrnamentStyle" />: a top-left corner mirrored to the other
///     three, straight edges between them, and whatever a skin adds on top (fills, gradients, a glow, a tiled
///     pattern, a 9-slice image). With no <see cref="Ornament" /> it renders the plain rounded-rectangle border
///     of an ordinary surface (background + hairline border + rounded corners). The frame is composed as three
///     layers — a rounded background beneath, the content, and a hit-transparent overlay on top — so the
///     ornament paints <em>over</em> the content edges and reserves no layout padding (Panel seals Render, hence
///     the background is its own bottom layer). A glow is applied to the overlay alone, never the content.
/// </summary>
public class OrnamentFrame : Panel
{
    // The frame's own background brush. NB: not the inherited Panel.Background — Panel's sealed Render would
    // fill that as a square, squaring off our rounded corners — so Panel.Background is left null and the
    // rounded fill is painted by the bottom layer from this property instead.
    public static readonly StyledProperty<IBrush?> FrameBackgroundProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(FrameBackground));

    // The line colour used when the ornament sets no stroke of its own.
    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(BorderBrush));

    public static readonly StyledProperty<double> BorderThicknessProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(BorderThickness), 1.0);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(CornerRadius), 5.0);

    // What the skin draws. Null = the plain rounded-rectangle default.
    public static readonly StyledProperty<OrnamentStyle?> OrnamentProperty =
        AvaloniaProperty.Register<OrnamentFrame, OrnamentStyle?>(nameof(Ornament));

    // The rounded background (bottom) and the ornament overlay (top), each a hit-transparent child so the
    // content sits between them and the border overlays it (see class summary).
    private readonly RenderLayer _background;
    private readonly RenderLayer _overlay;

    // A second copy of the ornament just beneath the overlay, used only when a style has both a glow and a shadow:
    // a visual takes one effect, so this copy casts the shadow while the overlay above it carries the glow.
    private readonly RenderLayer _shadowCaster;

    static OrnamentFrame()
    {
        AffectsMeasure<OrnamentFrame>(OrnamentProperty);
        AffectsArrange<OrnamentFrame>(CornerRadiusProperty, BorderThicknessProperty);
    }

    public OrnamentFrame()
    {
        _background = new RenderLayer(RenderBackground)
        {
            IsHitTestVisible = false
        };
        _overlay = new RenderLayer(RenderBorder)
        {
            IsHitTestVisible = false
        };
        _shadowCaster = new RenderLayer(RenderBorder)
        {
            IsHitTestVisible = false,
            IsVisible = false
        };

        // Light and dark skins can differ in every colour and image, so a variant flip redraws both layers.
        ActualThemeVariantChanged += (_, _) =>
        {
            _background.InvalidateVisual();
            RepaintOverlay();
        };
    }

    public IBrush? FrameBackground
    {
        get => GetValue(FrameBackgroundProperty);
        set => SetValue(FrameBackgroundProperty, value);
    }

    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public double BorderThickness
    {
        get => GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public OrnamentStyle? Ornament
    {
        get => GetValue(OrnamentProperty);
        set => SetValue(OrnamentProperty, value);
    }

    // Content inset the ornament asks for; 0 when it asks for none — the ornament overlays the content edges
    // rather than reserving space, but a skin can push the content in so a particular border has breathing room.
    public Thickness Padding => new(Ornament?.Padding ?? 0);

    // How far the frame's ornament visibly reaches in from the bounds: the skin's, else just the plain border line.
    public double OrnamentDepth => Ornament?.Depth ?? BorderThickness;

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private double EffectiveThickness => Ornament?.Thickness ?? BorderThickness;

    // The single content child — everything in Children except our own background / overlay layers.
    private Control? Content =>
        Children.FirstOrDefault(c =>
            !ReferenceEquals(c, _background) && !ReferenceEquals(c, _overlay) && !ReferenceEquals(c, _shadowCaster));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        var repaintsBackground = change.Property == FrameBackgroundProperty
                                 || change.Property == CornerRadiusProperty
                                 || change.Property == OrnamentProperty;
        if (repaintsBackground)
        {
            _background.InvalidateVisual();
        }

        // The overlay carries everything the ornament draws, so any change to it repaints the overlay and
        // refreshes the glow; the glow follows the stroke colour, hence BorderBrush.
        if (repaintsBackground || change.Property == BorderBrushProperty || change.Property == BorderThicknessProperty)
        {
            RepaintOverlay();
        }
    }

    // The overlay carries whichever effect the style has. With both a glow and a shadow, the shadow moves to the
    // caster beneath, whose own copy of the ornament the overlay then covers.
    private void RepaintOverlay()
    {
        var glow = OrnamentPainter.BuildGlow(Ornament, IsDark, BorderBrush);
        var shadow = OrnamentPainter.BuildShadow(Ornament, IsDark);
        var both = glow is not null && shadow is not null;

        _overlay.Effect = both ? glow : (IEffect?)glow ?? shadow;
        _shadowCaster.Effect = both ? shadow : null;
        _shadowCaster.IsVisible = both;
        _overlay.InvalidateVisual();
        _shadowCaster.InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureLayers();
        _background.Measure(availableSize);
        _overlay.Measure(availableSize);
        _shadowCaster.Measure(availableSize);

        var inset = Padding;
        var content = Content;
        if (content is null)
        {
            return new Size(inset.Left + inset.Right, inset.Top + inset.Bottom);
        }

        content.Measure(availableSize.Deflate(inset));
        return content.DesiredSize.Inflate(inset);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var full = new Rect(finalSize);
        _background.Arrange(full);

        var contentRect = full.Deflate(Padding);
        if (Content is { } content)
        {
            content.Arrange(contentRect);
            content.Clip = BuildContentClip(contentRect.Size);
        }

        _shadowCaster.Arrange(full);
        _overlay.Arrange(full);
        _background.InvalidateVisual();
        _overlay.InvalidateVisual();
        _shadowCaster.InvalidateVisual();
        return finalSize;
    }

    // Keep the background bottom-most and the stroke overlay top-most; the content sits between them.
    private void EnsureLayers()
    {
        if (!Children.Contains(_background))
        {
            Children.Insert(0, _background);
        }
        else if (Children.IndexOf(_background) != 0)
        {
            Children.Remove(_background);
            Children.Insert(0, _background);
        }

        // The shadow caster sits just beneath the overlay, so the content is under both. Reordered only when out of
        // place: this runs on every measure, and touching Children each time would keep invalidating layout.
        var inPlace = Children.Count >= 2
                      && ReferenceEquals(Children[^1], _overlay)
                      && ReferenceEquals(Children[^2], _shadowCaster);
        if (!inPlace)
        {
            Children.Remove(_shadowCaster);
            Children.Remove(_overlay);
            Children.Add(_shadowCaster);
            Children.Add(_overlay);
        }
    }

    // The rounded background and the border image's centre, painted beneath the content by the bottom layer.
    private void RenderBackground(DrawingContext context)
    {
        var (offset, size) = OrnamentLayout.FrameArea(Bounds.Size, Ornament?.Inset ?? 0);
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateTranslation(offset, offset)))
        {
            if (FrameBackground is { } background)
            {
                context.DrawRectangle(background, null, new RoundedRect(new Rect(size), CornerRadius));
            }

            OrnamentPainter.PaintCentre(context, size, Ornament, IsDark);
        }
    }

    // The ornament, painted over the content by the top layer.
    private void RenderBorder(DrawingContext context)
    {
        var (offset, size) = OrnamentLayout.FrameArea(Bounds.Size, Ornament?.Inset ?? 0);
        using (context.PushTransform(Matrix.CreateTranslation(offset, offset)))
        {
            OrnamentPainter.PaintOverlay(context, size, Ornament, IsDark, BorderBrush, BorderThickness, CornerRadius);
        }
    }

    // Clips the content to just inside the innermost border line, so a child's solid fills (header/footer bars,
    // the editor-name strip) are cut at the inner frame rather than bleeding into the border channel. The
    // transparent content areas are unaffected. When Padding already puts the content inside the inner line the
    // per-side inset is 0, so this is a no-op beyond rounding the corners.
    private Geometry BuildContentClip(Size content)
    {
        var innerEdge = Math.Max(0, Ornament?.Inset ?? 0) + EffectiveThickness + Math.Max(0, Ornament?.Gap ?? 0);
        var left = Math.Max(0, innerEdge - Padding.Left);
        var top = Math.Max(0, innerEdge - Padding.Top);
        var right = Math.Max(0, innerEdge - Padding.Right);
        var bottom = Math.Max(0, innerEdge - Padding.Bottom);
        var w = Math.Max(0, content.Width - left - right);
        var h = Math.Max(0, content.Height - top - bottom);
        return BuildRoundedRectGeometry(left, top, w, h, CornerRadius);
    }

    // A closed rounded rectangle at the given origin, used to clip the content.
    private static Geometry BuildRoundedRectGeometry(double x, double y, double w, double h, double radius)
    {
        var r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2.0));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x + r, y));
            ctx.LineTo(new Point(x + w - r, y));
            ctx.ArcTo(new Point(x + w, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x + w, y + h - r));
            ctx.ArcTo(new Point(x + w - r, y + h), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x + r, y + h));
            ctx.ArcTo(new Point(x, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x, y + r));
            ctx.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(true);
        }

        return geometry;
    }

    // A hit-transparent visual whose Render is delegated to the frame, letting the frame paint a layer either
    // beneath the content (background) or above it (strokes) — Avalonia renders a control behind its children.
    private sealed class RenderLayer(Action<DrawingContext> render) : Control
    {

        public override void Render(DrawingContext context) => render(context);
    }
}