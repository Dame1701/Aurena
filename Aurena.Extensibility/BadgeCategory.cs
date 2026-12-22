// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

// The kind of thing a MediaBadge classifies — the facet a filter groups by, and what the UI colours it by.
// UI-free by design: the host/UI maps a category to a colour and a filter groups the catalogue by it, but the
// contract itself knows nothing of either. FileFormat is a track's container/codec (MP3, FLAC, SID, AY);
// Platform is the source machine a chiptune plays on (Amstrad, Spectrum, C64), which the format alone can't
// convey; Kind is the owning collection's type (Album, Retro, Podcast), shown on a collection-level search
// row that has no single file format.
public enum BadgeCategory
{
    FileFormat,
    Platform,
    Kind
}