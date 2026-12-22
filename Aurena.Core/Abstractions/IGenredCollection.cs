// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Abstractions;

// A track collection that carries genre tags. Auto-mode reads these off the playing collection to
// choose an EQ curve. Genres live at the album level in this codebase (Album.Genres), so the capability
// sits on the collection rather than the individual track; collections without genres (e.g. tracker
// modules) simply don't implement it and auto-mode falls back to flat.
public interface IGenredCollection
{
    IReadOnlyList<string> Genres { get; }
}