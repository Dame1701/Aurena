// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// One module's scan signature: the file's last-scanned modified-ticks and size, plus the collection that owns
// it. All of a module's subsongs carry the same values, so this is taken once per distinct file. The walk uses
// it to recognise an unchanged module and skip re-loading it through the emulator; the collection id lets a
// skipped file still mark its collection touched, so the orphan prune doesn't drop a module just because it
// wasn't re-parsed. Pool + path form the snapshot key.
internal readonly record struct RetroFileSignature(
    MediaPoolId PoolId,
    string FilePath,
    long ModifiedTicks,
    long SizeBytes,
    RetroCollectionId? CollectionId);