// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Albums;

internal record AlbumContextInfo(
    AlbumId Id,
    string Name,
    string Artist,
    string DirectoryPath,
    MediaPoolId? MediaPoolId);