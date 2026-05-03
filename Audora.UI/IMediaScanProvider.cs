// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Icons;

namespace Audora.UI;

public interface IMediaScanProvider
{
    string Label { get; }
    IconDescriptor Icon { get; }
    MediaPluginViewModel ScanViewModel { get; }
}