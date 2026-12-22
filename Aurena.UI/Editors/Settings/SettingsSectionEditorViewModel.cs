// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     Base for a settings editor that renders the contributed <see cref="ISettingsSection" />s belonging to one
///     or more <see cref="SettingsSectionCategory" />s. Each concrete editor owns a slice of the category range
///     (Connectivity, AI, …) and pulls only its own sections out of the single injected section collection — so
///     a plugin still contributes blindly by category and the host never names it. Sections come back grouped in
///     the enum's declared order, then by type name for a stable tie-break.
/// </summary>
public abstract class SettingsSectionEditorViewModel : EditorViewModel
{
    protected SettingsSectionEditorViewModel(
        IEnumerable<ISettingsSection> sections, params SettingsSectionCategory[] ownedCategories)
    {
        var owned = ownedCategories.ToHashSet();
        Sections = sections
            .Where(s => owned.Contains(s.Category))
            .OrderBy(s => s.Category)
            .ThenBy(s => s.OrderInCategory)
            .ThenBy(s => s.GetType().Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The owned-category sections, rendered one after another by the editor's view.</summary>
    internal IReadOnlyList<ISettingsSection> Sections { get; }

    /// <summary>
    ///     These editors are pure frames around contributed sections, so an editor whose categories nobody
    ///     contributed to has nothing to render and drops off the strip. An editor that also carries a
    ///     host-owned panel overrides this back to true.
    /// </summary>
    public override bool HasContent => Sections.Count > 0;

    public override Task InitialiseAsync()
    {
        foreach (var section in Sections)
        {
            section.Initialise();
        }

        return Task.CompletedTask;
    }
}