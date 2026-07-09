// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
}