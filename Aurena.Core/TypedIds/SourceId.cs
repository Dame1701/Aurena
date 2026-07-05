// --------------------------------------------------------------
//  Copyright (c) 2026-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.TypedIds;

// The owning source of a track — the plugin that owns it (album, retro, podcast). Typed so it can't be
// confused with an arbitrary string and comparisons are compiler-checked. Each owning plugin declares its
// own value as a constant Guid; Core never enumerates the set (no registry), and no code outside a plugin
// constructs one — consumers read the id off the capability object they already hold (ITrackSource /
// ILibrarySource expose it), so nothing names a plugin.
//
// Backed by a Guid, not a string: EF Core auto-maps any string-convertible value object as a bare string
// and silently drops the value converter (proven by model inspection), so a string-backed id can't be
// value-converted. A Guid escapes that convention — the SourceIdValueConverter attaches and round-trips
// the value <-> a TEXT column, exactly as the prefixed-Guid TypedIds do. The trade is an opaque token in
// the DB/logs, accepted because the value is an internal discriminator we rarely eyeball there.
public readonly struct SourceId : IEquatable<SourceId>
{
    public static readonly SourceId Empty = new(Guid.Empty);

    private readonly Guid _value;

    public SourceId(Guid value) => _value = value;

    public bool Equals(SourceId other) => _value.Equals(other._value);

    public override bool Equals(object? obj) => obj is SourceId other && Equals(other);

    public override int GetHashCode() => _value.GetHashCode();

    public static bool operator ==(SourceId left, SourceId right) => left.Equals(right);

    public static bool operator !=(SourceId left, SourceId right) => !left.Equals(right);

    public static explicit operator Guid(SourceId id) => id._value;

    public static explicit operator SourceId(Guid id) => new(id);

    public override string ToString() => _value.ToString();
}
