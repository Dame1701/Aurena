// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace RetroFormats.Plugin.Settings;

internal sealed class AurenaSidSettingsFactory(RetroFormatsSettings settings) : ISettingsFactory
{
    public ISettings GetSettings() => new AurenaSidSettings(settings);
}