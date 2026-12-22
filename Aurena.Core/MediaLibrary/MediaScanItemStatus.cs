// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     How a scan-results row came to be: a brand-new item the scan discovered, an existing item the
///     scan found genuine changes in, an item the deep-loudness pass measured, one the pass could not
///     analyse, an item the scan skipped with a non-fatal caution (e.g. no player recognised the file), or
///     an item the artwork sweep fetched cover art for.  Shared by every media scanner's found-list so the
///     New / Updated / Analysed / Failed / Warning / Artwork badge reads the same everywhere.
/// </summary>
public enum MediaScanItemStatus
{
    Added,
    Updated,
    Analysed,
    Failed,
    Warning,
    Illustrated
}