// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace Audora.Core.Models;

public record AlbumContextInfo(AlbumId Id, string Name, string Artist, string DirectoryPath, Guid? MediaPoolId);
