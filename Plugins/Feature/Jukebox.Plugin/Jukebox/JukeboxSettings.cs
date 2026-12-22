// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Jukebox.Plugin.Jukebox;

internal class JukeboxSettings
{
    public const string SectionName = "Jukebox.Plugin";

    public bool CooldownEnabled { get; set; } = true;
    public int CooldownDurationSeconds { get; set; } = 30;
}