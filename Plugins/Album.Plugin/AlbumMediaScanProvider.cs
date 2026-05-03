// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.UI;
using Audora.UI;
using Audora.UI.Icons;
using Material.Icons;

namespace Album.Plugin;

public class AlbumMediaScanProvider : IMediaScanProvider
{
    public AlbumMediaScanProvider(MediaScanViewModel vm)
    {
        ScanViewModel = vm;
    }

    public string Label => "Albums";
    public IconDescriptor Icon => MaterialIconKind.BarcodeScan;
    public MediaPluginViewModel ScanViewModel { get; }
}