// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Core.TypedIds;

[AttributeUsage(AttributeTargets.Struct)]
public sealed class PrefixedGuidIdAttribute(string prefix) : Attribute
{
    public string Prefix { get; } = prefix;
}