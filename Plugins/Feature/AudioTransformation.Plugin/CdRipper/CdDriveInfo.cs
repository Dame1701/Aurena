// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.CdRipper;

internal record CdDriveInfo(string Device, string DisplayName)
{
    public override string ToString()
        => DisplayName;
}