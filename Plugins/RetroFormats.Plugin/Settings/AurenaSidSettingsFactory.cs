// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace RetroFormats.Plugin.Settings;

internal sealed class AurenaSidSettingsFactory(RetroFormatsSettings settings) : ISettingsFactory
{
    public ISettings GetSettings() => new AurenaSidSettings(settings);
}
