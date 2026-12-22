// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

public class ThemeSettings
{
    public const string SectionName = "Theme";

    /// <summary>Theme mode: System, Light, or Dark.</summary>
    public string Mode { get; set; } = "Dark";

    /// <summary>Accent source: System or Custom.</summary>
    public string AccentSource { get; set; } = "System";

    /// <summary>Custom accent colour in #RRGGBB format. Null when AccentSource is System.</summary>
    public string? CustomAccentColour { get; set; }

    /// <summary>Active skin name. Null selects the built-in default appearance.</summary>
    public string? SkinName { get; set; }

    /// <summary>
    ///     UI zoom multiplier applied to the type + control-height scale. Null follows the active skin's
    ///     suggested scale (else 1.0). Applied at startup, so a change takes effect on the next launch.
    /// </summary>
    public double? UiScale { get; set; }

    /// <summary>
    ///     Width in DIPs of one bar-plus-gap slot in the transport's VU meter. Narrower bars mean more of
    ///     them, and the count is derived from the meter's width, so it also grows with the window. Null
    ///     uses <see cref="DefaultVuBarPitch" />. Applied live.
    /// </summary>
    public double? VuBarPitch { get; set; }

    /// <summary>The bar width used when <see cref="VuBarPitch" /> is unset.</summary>
    public const double DefaultVuBarPitch = 14;

    /// <summary>Narrowest selectable bar — denser than this and the bars stop reading as separate.</summary>
    public const double MinVuBarPitch = 6;

    /// <summary>Widest selectable bar.</summary>
    public const double MaxVuBarPitch = 30;
}