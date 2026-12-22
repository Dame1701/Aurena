// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;

namespace Aurena.Core.Models;

public class TrackCollection
{
    public virtual Guid CollectionId { get; set; } = Guid.Empty;

    public virtual string Name { get; set; } = string.Empty;

    public virtual List<ITrack> OrderedTracks { get; set; } = [];

    public virtual bool IsEditable => false;

    /// <summary>
    ///     The plugin name that owns this collection type, used to switch to the correct
    ///     plugin tab when navigating back from the transport bar.
    /// </summary>
    public virtual string SourcePluginName => string.Empty;
}