// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

// The fields the shared media-pool display order sorts on. Implemented by both the Core
// model and the UI item so a single ordering (see MediaPoolSort) is reused wherever pools
// are listed. Mirror any property added here.
public interface IMediaPoolSortable
{
    string Name { get; }

    bool IsDefault { get; }
}