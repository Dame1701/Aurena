// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
//
// IsMeasured covers the middle state: a track the running analysis has just measured, but whose group has not
// committed yet (album gain needs every track first, so the value lands a moment later). It draws the same
// filled "analysed" glyph at half brightness — the work on that track really is done, so it reads as done,
// while the softer fill distinguishes it from a row whose figures are actually stored. It goes to full
// strength the moment the group commits. The tooltip says as much rather than claiming figures it lacks.
public class LoudnessBadge : Control
{
    // Phosphor icons are authored on a 256x256 canvas.
    private const double IconCanvas = 256;

    // How bright the glyph is for a measured-but-not-yet-committed track: half the lit strength, which sits
    // clearly between the unlit grey and a stored measurement. One place to tune the middle state.
    private const double MeasuredOpacity = 0.5;

    public static readonly StyledProperty<Loudness?> LoudnessProperty =
        AvaloniaProperty.Register<LoudnessBadge, Loudness?>(nameof(Loudness));

    /// <summary>
    ///     Light the glyph for a track measured by a run whose group has yet to commit — see the note above.
    ///     Ignored once <see cref="Loudness" /> arrives, which lights it anyway and brings the real tooltip.
    /// </summary>
    public static readonly StyledProperty<bool> IsMeasuredProperty =
        AvaloniaProperty.Register<LoudnessBadge, bool>(nameof(IsMeasured));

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
        AffectsRender<LoudnessBadge>(
            LoudnessProperty, IsMeasuredProperty, IconSizeProperty, LitBrushProperty, UnlitBrushProperty);
        AffectsMeasure<LoudnessBadge>(IconSizeProperty);
    }

    public LoudnessBadge()
    {
        ToolTip.SetTip(this, DescribeTooltip(Loudness, IsMeasured));
    }

    public Loudness? Loudness
    {
        get => GetValue(LoudnessProperty);
        set => SetValue(LoudnessProperty, value);
    }

    public bool IsMeasured
    {
        get => GetValue(IsMeasuredProperty);
        set => SetValue(IsMeasuredProperty, value);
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

    // A stored value always wins: once the group commits, the row is analysed outright, whatever the
    // transient flag still says.
    internal static GlyphState StateOf(Loudness? loudness, bool isMeasured)
        => loudness is not null
            ? GlyphState.Analysed
            : isMeasured
                ? GlyphState.Measured
                : GlyphState.Unanalysed;

    // The tooltip copy — the whole reason the badge is more than a coloured dot. Leads with the track
    // gain (the figure that matters at playback), then names where the measurement came from so a rough
    // tag value reads differently from a deep analysis; "Not analysed" when there is no measurement.
    internal static string DescribeTooltip(Loudness? loudness, bool isMeasured = false)
    {
        if (loudness is null)
        {
            // Measured a moment ago but not yet committed with its group: the glyph is lit, so the tooltip
            // must not read "Not analysed" — it says the work is done and the figures are on their way.
            return isMeasured ? "Gain: Just measured…" : "Gain: Not analysed";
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

        // The run's rows fill in at half strength as it works, then come up to full together when the group
        // commits — the same filled glyph throughout, so nothing swaps shape as the value lands.
        var state = StateOf(Loudness, IsMeasured);
        var geometry = state == GlyphState.Unanalysed ? UnanalysedGeometry.Value : AnalysedGeometry.Value;
        var brush = state == GlyphState.Unanalysed ? UnlitBrush : LitBrush;
        if (brush is null)
        {
            return;
        }

        var scale = IconSize / IconCanvas;
        var yOffset = Math.Max(0, (Bounds.Height - IconSize) / 2);
        using (context.PushOpacity(state == GlyphState.Measured ? MeasuredOpacity : 1d))
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(0, yOffset)))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LoudnessProperty || change.Property == IsMeasuredProperty)
        {
            ToolTip.SetTip(this, DescribeTooltip(Loudness, IsMeasured));
        }
    }

    // Which of the three things the glyph can be saying, chosen here rather than inside Render so the choice
    // is unit-testable (the drawing itself is not, as with StarRatingControl).
    internal enum GlyphState
    {
        /// <summary>No measurement, and none in progress — the dim outline glyph.</summary>
        Unanalysed,

        /// <summary>Measured by a run whose group has yet to commit — the filled glyph at half strength.</summary>
        Measured,

        /// <summary>A stored measurement — the filled glyph at full strength.</summary>
        Analysed
    }
}