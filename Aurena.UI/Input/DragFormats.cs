// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Avalonia.Input;

namespace Aurena.UI.Input;

public static class DragFormats
{
    public static readonly DataFormat<ITrack> AlbumTrack = DataFormat.CreateInProcessFormat<ITrack>("AlbumTrack");
}