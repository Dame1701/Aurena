// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.TypedIds;

[AttributeUsage(AttributeTargets.Struct)]
public sealed class PrefixedGuidIdAttribute(string prefix) : Attribute
{
    public string Prefix { get; } = prefix;
}