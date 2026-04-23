// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Media;

namespace Audora.UI;

/// <summary>
/// Marker interface implemented by Jukebox.Plugin's now-playing ViewModel.
/// Registered in DI only when the plugin is loaded; absence means jukebox is unavailable.
/// </summary>
public interface IJukeboxNowPlayingViewModel : IPluginDetailsViewModel
{
    Geometry? JukeboxModeIcon { get; }
}
