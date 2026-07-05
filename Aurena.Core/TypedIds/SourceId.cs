// --------------------------------------------------------------
//  Copyright (c) 2026-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.TypedIds;

// The owning source of a track — the plugin that owns it, e.g. "album", "retro", "podcast". Typed so it
// can't be confused with an arbitrary string and comparisons are compiler-checked. Each owning plugin
// declares its own value as a const; Core never enumerates the set (no registry). Backed by a string
// rather than a Guid on purpose: there are a handful of hand-chosen sources, the value is an internal
// discriminator (never user-facing), and a short readable token indexes and stores more cheaply than a
// Guid-as-TEXT while staying greppable in the DB and logs.
//
// The backing value is reached through a METHOD (ToProviderString), not a public property or a conversion
// operator: EF Core auto-maps any type convertible TO string — via a public single property or an
// `operator string` — as a bare string and silently drops the value converter (proven by model
// inspection; a Guid-backed id escapes because Guid is not the string fallback). A method is invisible to
// that convention, so the SourceIdValueConverter stays attached and round-trips the value <-> TEXT column.
public readonly struct SourceId : IEquatable<SourceId>
{
    private readonly string _value;

    public SourceId(string value) => _value = value;

    public string ToProviderString() => _value;

    public bool Equals(SourceId other) => string.Equals(_value, other._value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is SourceId other && Equals(other);

    public override int GetHashCode() => _value is null ? 0 : _value.GetHashCode(StringComparison.Ordinal);

    public static bool operator ==(SourceId left, SourceId right) => left.Equals(right);

    public static bool operator !=(SourceId left, SourceId right) => !left.Equals(right);

    public override string ToString() => _value ?? string.Empty;
}
