// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;

namespace Audora.ViewModels;

public class PlaylistEditorViewModel
{
    public ObservableCollection<TrackViewModel> PlaylistTracks { get; } = [];
}