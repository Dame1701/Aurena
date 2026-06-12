// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Jukebox.Plugin.Jukebox;

internal class JukeboxSettings
{
    public const string SectionName = "Jukebox.Plugin";

    public bool CooldownEnabled { get; set; } = true;
    public int CooldownDurationSeconds { get; set; } = 30;
}