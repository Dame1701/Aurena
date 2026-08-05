// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.TypedIds;

[AttributeUsage(AttributeTargets.Struct)]
public sealed class PrefixedGuidIdAttribute(string prefix) : Attribute
{
    public string Prefix { get; } = prefix;
}