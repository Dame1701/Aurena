// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Jukebox.Plugin.Configuration;

public class JukeboxSettings
{
    public const string SectionName = "Jukebox";

    public bool CooldownEnabled { get; set; } = true;
    public int CooldownDurationSeconds { get; set; } = 30;
}