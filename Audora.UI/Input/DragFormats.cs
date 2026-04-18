// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.UI.Input;

public static class DragFormats
{
    public static readonly DataFormat<Track> AlbumTrack = DataFormat.CreateInProcessFormat<Track>("AlbumTrack");
    public static readonly DataFormat<ListBox> Source = DataFormat.CreateInProcessFormat<ListBox>("DragSource");
}
