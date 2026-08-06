// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Core.Models;
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Common;

// A read-only loudness indicator: a single gauge glyph, lit when the track has a measurement and dim when
// it hasn't, with the numeric detail in the tooltip. Machine-produced and never edited here, so — unlike
// StarRatingControl — there is no pointer handling or two-way write-back. Drawn directly (no child
// controls) so it stays cheap inside virtualized track rows.
public class LoudnessBadge : Control
{
    // Phosphor icons are authored on a 256x256 canvas.
    private const double IconCanvas = 256;

    public static readonly StyledProperty<Loudness?> LoudnessProperty =
        AvaloniaProperty.Register<LoudnessBadge, Loudness?>(nameof(Loudness));

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<LoudnessBadge, double>(nameof(IconSize), 14);

    public static readonly StyledProperty<IBrush?> LitBrushProperty =
        AvaloniaProperty.Register<LoudnessBadge, IBrush?>(
            nameof(LitBrush), new SolidColorBrush(Color.FromRgb(0x4C, 0x9F, 0x70)));

    public static readonly StyledProperty<IBrush?> UnlitBrushProperty =
        AvaloniaProperty.Register<LoudnessBadge, IBrush?>(
            nameof(UnlitBrush), new SolidColorBrush(Color.FromArgb(80, 128, 128, 128)));

    // Filled when analysed, outline when not — the same lit/dim distinction StarRatingControl draws.
    // Lazy so parsing the geometry (which needs Avalonia's render interface) happens on first draw, not at
    // type-init — that keeps the pure DescribeTooltip helper callable from headless unit tests.
    private static readonly Lazy<Geometry> AnalysedGeometry =
        new(() => PhosphorIcons.Geometry(PackIconPhosphorIconsKind.SpeakerHighFill));

    private static readonly Lazy<Geometry> UnanalysedGeometry =
        new(() => PhosphorIcons.Geometry(PackIconPhosphorIconsKind.SpeakerHigh));

    static LoudnessBadge()
    {
        AffectsRender<LoudnessBadge>(LoudnessProperty, IconSizeProperty, LitBrushProperty, UnlitBrushProperty);
        AffectsMeasure<LoudnessBadge>(IconSizeProperty);
    }

    public LoudnessBadge()
    {
        ToolTip.SetTip(this, DescribeTooltip(Loudness));
    }

    public Loudness? Loudness
    {
        get => GetValue(LoudnessProperty);
        set => SetValue(LoudnessProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public IBrush? LitBrush
    {
        get => GetValue(LitBrushProperty);
        set => SetValue(LitBrushProperty, value);
    }

    public IBrush? UnlitBrush
    {
        get => GetValue(UnlitBrushProperty);
        set => SetValue(UnlitBrushProperty, value);
    }

    // The tooltip copy — the whole reason the badge is more than a coloured dot. Leads with the track
    // gain (the figure that matters at playback), then names where the measurement came from so a rough
    // tag value reads differently from a deep analysis; "Not analysed" when there is no measurement.
    internal static string DescribeTooltip(Loudness? loudness)
    {
        if (loudness is null)
        {
            return "Gain: Not analysed";
        }

        var gain = loudness.TrackGainDb.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
        var source = SourceLabel(loudness.Origin);
        return source is null ? $"Gain: {gain} dB" : $"Gain: {gain} dB ({source})";
    }

    // The human-readable provenance shown in the tooltip. None (a value migrated from before origin was
    // tracked) has nothing meaningful to name, so it shows no source suffix.
    private static string? SourceLabel(LoudnessOrigin origin)
        => origin switch
        {
            LoudnessOrigin.DeepAnalysis => "Deep",
            LoudnessOrigin.ReplayGainTag => "ReplayGain",
            LoudnessOrigin.AppleSoundCheck => "Sound Check",
            _ => null
        };

    protected override Size MeasureOverride(Size availableSize)
        => new(IconSize, IconSize);

    public override void Render(DrawingContext context)
    {
        // A transparent fill across the whole control makes the entire badge area hit-testable — so the
        // tooltip appears anywhere over it, not only on the painted glyph pixels (as StarRatingControl does).
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        var analysed = Loudness is not null;
        var geometry = analysed ? AnalysedGeometry.Value : UnanalysedGeometry.Value;
        var brush = analysed ? LitBrush : UnlitBrush;
        if (brush is null)
        {
            return;
        }

        var scale = IconSize / IconCanvas;
        var yOffset = Math.Max(0, (Bounds.Height - IconSize) / 2);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(0, yOffset)))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LoudnessProperty)
        {
            ToolTip.SetTip(this, DescribeTooltip(Loudness));
        }
    }
}
