// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Album.Plugin.Data.Models;

internal record AlbumContextInfo(
    AlbumId Id,
    string Name,
    string Artist,
    string DirectoryPath,
    MediaPoolId? MediaPoolId);