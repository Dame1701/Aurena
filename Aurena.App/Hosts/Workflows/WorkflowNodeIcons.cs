// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Resolves the Phosphor glyph name a node declares in its
///     <see cref="Aurena.Workflow.Abstractions.WorkflowNodeDisplay" />
///     to an <see cref="IconDescriptor" /> the diagram can render. The name crosses the abstractions boundary as
///     a string (which must not reference Avalonia), so the parse happens here, at the one place that knows
///     about glyphs. An unrecognised name degrades to a generic glyph rather than throwing — a node from a
///     newer plugin naming a glyph this build does not have should still draw a card.
/// </summary>
internal static class WorkflowNodeIcons
{
    private static readonly ConcurrentDictionary<string, IconDescriptor> Cache = new(StringComparer.Ordinal);

    public static IconDescriptor For(string iconName) =>
        Cache.GetOrAdd(iconName, static name =>
            Enum.TryParse<PackIconPhosphorIconsKind>(name, out var kind)
                ? kind
                : PackIconPhosphorIconsKind.QuestionMark);
}