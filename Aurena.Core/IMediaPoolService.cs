// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core;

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

    // Adds a fully-formed pool — used for network pools, which carry a kind + connection descriptor a plain
    // name/path can't express. The pool's Id is respected (the editor generates it up front so credentials can
    // be keyed to it before the row exists).
    Task<MediaPool> AddAsync(MediaPool pool);

    Task UpdateAsync(MediaPool pool);

    // Records when the given pools were last scanned (UTC), in one batched write. Called by the scan coordinator
    // for the pools a run actually walked, so the Scan tab can show "Last scanned: …". A no-op for an empty set.
    Task SetLastScannedAsync(IReadOnlyCollection<MediaPoolId> ids, DateTime whenUtc);

    // Sets the live location of a network pool to its current mount point (or null when unmounted). Not
    // persisted — a mount point is transient; the pool's descriptor is its identity. Reads (Resolve / GetById)
    // then resolve against this location, so scanning and playback work unchanged wherever the share mounts.
    Task SetRuntimeRootPathAsync(MediaPoolId id, string? rootPath);

    Task DeleteAsync(MediaPoolId id);

    Task SetDefaultAsync(MediaPoolId id);
}