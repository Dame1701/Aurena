// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.Core;

// The single gateway to media pools. Pools are cached in memory; path resolution
// happens here so relative<->absolute conversion never touches the database and
// absolute paths are never stored on a model. The repository is an internal
// implementation detail of this service.
public interface IMediaPoolService
{
    Task<IReadOnlyList<MediaPool>> GetAllAsync();

    MediaPool? GetById(MediaPoolId id);

    // Resolve a track's pool-relative FilePath to an absolute path at the point of use.
    // URL-backed and placeholder tracks (plain ITrack, not IFileTrack) pass through unchanged.
    string ResolvePath(ITrack track);

    string Resolve(MediaPoolId mediaPoolId, string relativePath);

    string ToRelative(MediaPoolId mediaPoolId, string absolutePath);

    Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault);

    Task UpdateAsync(MediaPool pool);

    Task DeleteAsync(MediaPoolId id);

    Task SetDefaultAsync(MediaPoolId id);
}
