// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Album.Plugin.Models;

public record AlbumContextInfo(AlbumId Id, string Name, string Artist, string DirectoryPath, Guid? MediaPoolId);