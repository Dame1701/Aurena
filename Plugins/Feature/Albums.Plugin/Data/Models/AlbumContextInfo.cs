// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

internal record AlbumContextInfo(
    AlbumId Id,
    string Name,
    string Artist,
    string DirectoryPath,
    MediaPoolId? MediaPoolId);