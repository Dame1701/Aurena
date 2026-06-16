// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Icons;

namespace Aurena.UI;

internal interface IMediaScanProvider
{
    string Label { get; }
    IconDescriptor Icon { get; }
    MediaPluginViewModel ScanViewModel { get; }
}