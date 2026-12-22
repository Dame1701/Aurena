// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     The theme a settings section belongs to. The host orders the contributed sections by this — grouping
///     related features and pushing niche ones down — without ever naming an individual plugin: a section
///     declares its own category, the host sorts generically. The enum's declared order <b>is</b> the on-screen
///     group order (top to bottom); within a category, sections fall back to a stable by-name order.
/// </summary>
public enum SettingsSectionCategory
{
    /// <summary>Your collection: scanning, indexing, track identification.</summary>
    Library,

    /// <summary>Remote access and servers (Remote Web, Subsonic).</summary>
    Connectivity,

    /// <summary>
    ///     What Aurena hands to the operating system it is running on: its now-playing surface, the media
    ///     keys, the sleep timer. Sorts next to Connectivity because both are about Aurena's edges, but they
    ///     are not the same edge — Connectivity is who may reach in over a network, this is what the machine
    ///     Aurena is running on is told.
    /// </summary>
    OsIntegration,

    /// <summary>Background automation (Workflows).</summary>
    Automation,

    /// <summary>AI generators (e.g. AudioMuse playlist generation).</summary>
    Ai,

    /// <summary>The conversational MCP assistant.</summary>
    Assistant,

    /// <summary>Outbound notifications — email and alerts. Niche plumbing, so it sorts last.</summary>
    Notifications
}

/// <summary>
///     A view-model that contributes an expandable section to one of the category-mapped settings editors
///     (see <see cref="SettingsSectionEditorViewModel" />). A plugin registers its section view-model as an
///     <c>ISettingsSection</c> (plus a global DataTemplate mapping it to a view) to surface its settings inside
///     the shared settings editors — routed purely by its <see cref="Category" /> — without owning a top-level
///     editor of its own.
/// </summary>
public interface ISettingsSection
{
    /// <summary>Which themed group this section sorts into. See <see cref="SettingsSectionCategory" />.</summary>
    SettingsSectionCategory Category { get; }

    /// <summary>
    ///     Manual rank within the section's <see cref="Category" />: lower sorts higher. Defaults to <c>0</c>,
    ///     leaving unordered peers to a stable by-type-name fallback; a section overrides this to claim a
    ///     deliberate slot (e.g. float above its category peers) rather than relying on that incidental order.
    /// </summary>
    int OrderInCategory => 0;

    /// <summary>
    ///     Called by the Settings editor each time it opens, after construction. Sections that need to
    ///     refresh live state on open (e.g. request a server's current status) do it here; sections whose
    ///     state is fully established in their constructor can leave this empty.
    /// </summary>
    void Initialise();
}