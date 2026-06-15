// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

public sealed class MediaPool : IMediaPoolSortable
{
    public MediaPoolId Id { get; set; } = MediaPoolId.Generate();
    public string RootPath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }

    public string ToAbsolute(string path)
    {
        return FileUtilities.ToAbsolutePath(RootPath, path);
    }

    public string ToRelative(string path)
    {
        return FileUtilities.ToRelativePath(RootPath, path);
    }
}