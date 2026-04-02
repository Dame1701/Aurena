// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class ThemeSettings
{
    public const string SectionName = "Theme";

    /// <summary>Theme mode: System, Light, or Dark.</summary>
    public string Mode { get; set; } = "Dark";

    /// <summary>Accent source: System or Custom.</summary>
    public string AccentSource { get; set; } = "System";

    /// <summary>Custom accent colour in #RRGGBB format. Null when AccentSource is System.</summary>
    public string? CustomAccentColour { get; set; }
}
