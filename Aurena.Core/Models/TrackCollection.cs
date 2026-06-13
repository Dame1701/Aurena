// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using MessagePack;

namespace Aurena.Core.Models;

[MessagePackObject(true)]
public class TrackCollection
{
    public virtual Guid CollectionId { get; set; } = Guid.Empty;

    public virtual string Name { get; set; } = string.Empty;

    public virtual string Artist { get; set; } = string.Empty;

    public virtual uint Year { get; set; } = 0;

    public virtual string? ArtworkPath { get; set; }

    [IgnoreMember] public virtual List<ITrack> OrderedTracks { get; set; } = [];

    public virtual bool IsEditable => false;

    /// <summary>
    ///     The plugin name that owns this collection type, used to switch to the correct
    ///     plugin tab when navigating back from the transport bar.
    /// </summary>
    public virtual string SourcePluginName => string.Empty;
}