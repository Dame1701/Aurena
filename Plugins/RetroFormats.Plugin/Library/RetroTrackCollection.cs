// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackCollection : TrackCollection
{
    public override string SourcePluginName => "Retro";
    public RetroCollection? SourceCollection { get; init; }
}