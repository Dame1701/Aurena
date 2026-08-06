// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     How a scan-results row came to be: a brand-new item the scan discovered, an existing item the
///     scan found genuine changes in, or an item the deep-loudness pass measured.  Shared by every
///     media scanner's found-list so the New / Updated / Analysed badge reads the same everywhere.
/// </summary>
public enum MediaScanItemStatus
{
    Added,
    Updated,
    Analysed
}