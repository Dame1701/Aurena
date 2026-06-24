// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace AudioTransformation.Plugin.CdRipper;

internal record CdDriveInfo(string Device, string DisplayName)
{
    public override string ToString()
    {
        return DisplayName;
    }
}