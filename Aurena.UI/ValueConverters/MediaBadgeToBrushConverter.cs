// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.Extensibility;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Aurena.UI.ValueConverters;

// Gives each badge its own fixed colour, so a given file type or platform (FLAC, MP3, SID, Spectrum, …) reads
// in the same colour everywhere it appears. The everyday badges map to a hand-picked swatch (so the common set
// is visually well-separated and reads intentionally); any other badge — including a plugin's newly-registered
// one — maps deterministically from its stable Key, so it lands on the same swatch across runs and machines
// with no per-badge colour table to maintain. The colours themselves live in the theme palette
// (Themes/Palette.axaml, AurenaBadge*Brush); this only picks which key applies, then resolves the brush from
// the application's resources. One-way: a badge's colour is never written back from the pill.
public sealed class MediaBadgeToBrushConverter : IValueConverter
{
    public static readonly MediaBadgeToBrushConverter Instance = new();

    // The pastel-rainbow palette resource keys (Themes/Palette.axaml), in hue order. Any un-curated badge
    // hashes into this list.
    private static readonly IReadOnlyList<string> PaletteKeys =
    [
        "AurenaBadgeRoseBrush", "AurenaBadgeRedBrush", "AurenaBadgeOrangeBrush", "AurenaBadgeAmberBrush",
        "AurenaBadgeYellowBrush", "AurenaBadgeLimeBrush", "AurenaBadgeGreenBrush", "AurenaBadgeEmeraldBrush",
        "AurenaBadgeTealBrush", "AurenaBadgeCyanBrush", "AurenaBadgeSkyBrush", "AurenaBadgeBlueBrush",
        "AurenaBadgeVioletBrush", "AurenaBadgeMagentaBrush"
    ];

    // Hand-picked colours for the everyday formats and platforms, spread round the wheel so badges that show
    // together read as clearly different — the lossless formats cluster in greens/teals and the lossy ones in
    // blues/violets, while the chiptune formats and each machine take their own well-separated hue (SID red vs
    // AY yellow; Spectrum magenta vs C64 cyan vs Amstrad orange, so an ".ay" tune's format and machine never
    // collide).
    private static readonly IReadOnlyDictionary<string, string> Curated =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Album / podcast file formats.
            ["flac"] = "AurenaBadgeGreenBrush",
            ["alac"] = "AurenaBadgeEmeraldBrush",
            ["wav"] = "AurenaBadgeTealBrush",
            ["aiff"] = "AurenaBadgeCyanBrush",
            // An alias extension takes its format's colour, so the same colour always means the same format:
            // .aif is AIFF, .mpp is Musepack, .mp4 is the same MPEG-4 container as .m4a.
            ["aif"] = "AurenaBadgeCyanBrush",
            ["mp3"] = "AurenaBadgeBlueBrush",
            ["m4a"] = "AurenaBadgeVioletBrush",
            ["mp4"] = "AurenaBadgeVioletBrush",
            ["aac"] = "AurenaBadgeMagentaBrush",
            ["ogg"] = "AurenaBadgeOrangeBrush",
            ["opus"] = "AurenaBadgeAmberBrush",
            ["wma"] = "AurenaBadgeSkyBrush",
            // The palette holds 14 hues and the format vocabulary has outgrown it, so these three land on a
            // hue their family already uses rather than hashing to an arbitrary one — APE and WavPack in the
            // greens/teals with the other lossless formats, Musepack in the blues with the other lossy ones.
            // The pairing is deliberate: a shared hue always means a shared family here.
            ["ape"] = "AurenaBadgeLimeBrush",
            ["wv"] = "AurenaBadgeEmeraldBrush",
            ["mpc"] = "AurenaBadgeSkyBrush",
            ["mpp"] = "AurenaBadgeSkyBrush",
            // TTA shares FLAC's green: both are lossless *compressed*, where WAV's teal and AIFF's cyan are
            // the uncompressed pair. Not Lime, which the "Album" collection badge already owns — the two can
            // appear on one tile, and that is the collision this palette is arranged to avoid.
            ["tta"] = "AurenaBadgeGreenBrush",
            // Retro chiptune formats.
            ["sid"] = "AurenaBadgeRedBrush",
            ["ay"] = "AurenaBadgeYellowBrush",
            ["beeper"] = "AurenaBadgeRoseBrush",
            // Collection kinds.
            ["album"] = "AurenaBadgeLimeBrush",
            ["retro"] = "AurenaBadgeVioletBrush",
            ["podcast"] = "AurenaBadgeCyanBrush",
            // Platforms.
            ["c64"] = "AurenaBadgeCyanBrush",
            ["zxspectrum"] = "AurenaBadgeMagentaBrush",
            ["amstradcpc"] = "AurenaBadgeOrangeBrush",
            ["amiga"] = "AurenaBadgeRoseBrush",
            ["atarist"] = "AurenaBadgeEmeraldBrush",
            ["pc"] = "AurenaBadgeSkyBrush"
        };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is MediaBadge badge ? Resolve(ResourceKeyFor(badge)) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => null;

    // Which palette resource a badge uses — a curated pick for the everyday badges, else a stable hash into
    // the palette. Pure (no Avalonia lookup) so the mapping is unit-testable without an application.
    internal static string ResourceKeyFor(MediaBadge badge)
        => Curated.TryGetValue(badge.Key, out var curated)
            ? curated
            : PaletteKeys[(int)(StableHash(badge.Key) % (uint)PaletteKeys.Count)];

    private static IBrush? Resolve(string resourceKey)
        => Application.Current is { } app
           && app.TryGetResource(resourceKey, app.ActualThemeVariant, out var value)
           && value is IBrush brush
            ? brush
            : null;

    // A process-stable FNV-1a hash — unlike string.GetHashCode (randomised per run), this maps a Key to the
    // same swatch every launch, which is the whole point of a per-type colour.
    private static uint StableHash(string key)
    {
        var hash = 2166136261;
        foreach (var c in key)
        {
            hash ^= char.ToLowerInvariant(c);
            hash *= 16777619;
        }

        return hash;
    }
}