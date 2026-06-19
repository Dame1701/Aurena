// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.MediaLibrary;

/// <summary>
///     How a scan-results row came to be: a brand-new item the scan discovered, or an existing
///     item the scan found genuine changes in.  Shared by every media scanner's found-list so the
///     New / Updated badge reads the same everywhere.
/// </summary>
public enum MediaScanItemStatus
{
    Added,
    Updated
}
