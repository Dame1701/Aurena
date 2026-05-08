// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.UI.Input;

public static class DragFormats
{
    public static readonly DataFormat<ITrack> AlbumTrack = DataFormat.CreateInProcessFormat<ITrack>("AlbumTrack");
    public static readonly DataFormat<ListBox> Source = DataFormat.CreateInProcessFormat<ListBox>("DragSource");
}