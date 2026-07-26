// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     How a node presents itself in the Workflows tab's node diagram. Declared by the node's own registration
///     so each plugin owns its node's presentation — the host never hardcodes a label for a node it does not
///     own, and a newly-contributed node reads correctly without a host edit.
///     <para>
///         <see cref="IconName" /> is a plain string rather than a UI type because the abstractions must not
///         reference Avalonia (§6); the host resolves it to a glyph and falls back to a generic one when the
///         name does not match.
///     </para>
/// </summary>
/// <param name="Label">The short title on the card ("Write tags").</param>
/// <param name="Description">A one-line explanation, shown on hover ("Write tags to the album's files").</param>
/// <param name="IconName">A Phosphor glyph name ("Tag", "MusicNotes"); unmatched names get a generic glyph.</param>
public readonly record struct WorkflowNodeDisplay(
    string Label,
    string Description,
    string IconName)
{
    /// <summary>
    ///     The stand-in for a node whose plugin has been removed since the workflow was persisted (§7): the
    ///     registry no longer knows the name, but a recovered workflow still lists it, so the diagram shows a
    ///     prettified form of the logical name rather than a blank card.
    /// </summary>
    public static WorkflowNodeDisplay Unknown(string logicalName) =>
        new(Prettify(logicalName), "This step's plugin is no longer installed.", "QuestionMark");

    private static string Prettify(string logicalName)
    {
        var words = logicalName.Replace('-', ' ').Replace('_', ' ').Trim();
        return words.Length == 0 ? logicalName : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
