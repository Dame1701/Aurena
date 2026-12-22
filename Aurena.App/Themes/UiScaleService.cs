// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.Themes;

/// <summary>
///     Applies an accessibility-style UI zoom by scaling the type + control-height tokens together, so text
///     and the fixed-height rows tuned to it grow in proportion. The tokens are <c>x:Double</c> app resources
///     consumed overwhelmingly via <c>StaticResource</c> (resolved once at control load), so this must run
///     before the shell and its views are built — replacing an entry does not reflow already-loaded consumers.
///     That is also why a scale change takes effect on the next launch rather than live.
/// </summary>
internal static class UiScaleService
{

    // Guard rails around the offered 0.9–1.25 range; a malformed persisted value can't blow up the layout.
    private const double MinScale = 0.8;
    private const double MaxScale = 1.5;
    // The full type scale plus the standard control height. Line-height/padding tokens don't exist as
    // resources — they ride on these, so scaling the two keeps a row's text and its height in proportion.
    private static readonly string[] ScaledKeys =
    [
        "TitleTextRegular", "SubtitleTextRegular", "HeadingTextRegular", "BodyTextRegular",
        "LabelTextRegular", "CaptionTextRegular", "DescriptionTextRegular", "MicroTextRegular",
        "BodyTextMono", "LabelTextMono", "CaptionTextMono",
        "TileTitleTextRegular",
        "StandardControlHeight",
        "IconSizeExtraSmall", "IconSizeSmall", "IconSizeMedium",
        "IconSizeLarge", "IconSizeExtraLarge", "IconSizeHuge"
    ];

    // The pristine (unscaled) token values, captured once so re-applying always computes base × scale rather
    // than compounding on an already-scaled value.
    private static readonly Dictionary<string, double> BaseValues = new(StringComparer.Ordinal);

    /// <summary>
    ///     The clamped scale currently in effect (1.0 = unscaled), so code that positions fixed-size chrome —
    ///     which sizes to the scaled control-height tokens but can't consume them as resources — scales to match.
    /// </summary>
    public static double CurrentScale { get; private set; } = 1.0;

    public static void Apply(Application app, double scale)
    {
        scale = Math.Clamp(scale, MinScale, MaxScale);
        CurrentScale = scale;

        foreach (var key in ScaledKeys)
        {
            if (!BaseValues.TryGetValue(key, out var baseValue))
            {
                if (!app.TryGetResource(key, null, out var existing) || existing is not double current)
                {
                    continue;
                }

                baseValue = current;
                BaseValues[key] = current;
            }

            app.Resources[key] = baseValue * scale;
        }
    }
}