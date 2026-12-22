// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Gst;

namespace Aurena.Audio.GStreamer;

internal static class GStreamerElementExtensions
{
    // Create a mandatory pipeline element, failing loudly if its factory isn't in the plugin registry.
    // Keyed off the factory name so the error message can never drift from the factory actually requested.
    internal static Element MakeRequired(this string factoryName, string elementName) =>
        ElementFactory.Make(factoryName, elementName)
        ?? throw new InvalidOperationException($"Failed to create {factoryName} element");

    // Create an optional pipeline element, returning null (rather than throwing) when its factory isn't in
    // the registry. The caller degrades gracefully — omitting the element from the chain — so a missing
    // equaliser or spectrum plugin leaves audio playing. The intent-signalling counterpart to MakeRequired.
    internal static Element? MakeOptional(this string factoryName, string? elementName) =>
        ElementFactory.Make(factoryName, elementName);
}