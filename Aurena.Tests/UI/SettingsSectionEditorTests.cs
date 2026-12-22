// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The old one-editor "General Settings" was split into four category-mapped editors. Each pulls only its own
// categories out of the single contributed-section collection — so a plugin still contributes blindly by
// category and the host never names it — and orders them by the enum's declared group order.
public sealed class SettingsSectionEditorTests
{
    [Fact]
    public void EachEditor_ExposesOnlyItsOwnedCategories()
    {
        // A section for every category, handed to every editor.
        var all = new[]
        {
            new FakeSection(SettingsSectionCategory.Library),
            new FakeSection(SettingsSectionCategory.Connectivity),
            new FakeSection(SettingsSectionCategory.OsIntegration),
            new FakeSection(SettingsSectionCategory.Automation),
            new FakeSection(SettingsSectionCategory.Ai),
            new FakeSection(SettingsSectionCategory.Assistant),
            new FakeSection(SettingsSectionCategory.Notifications)
        };

        Assert.Equal(
            [SettingsSectionCategory.Library],
            CategoriesOf(NewLibrary(all)));
        Assert.Equal(
            [SettingsSectionCategory.Connectivity],
            CategoriesOf(new ConnectivityEditorViewModel(all)));
        // AI groups the two model-driven categories, in the enum's declared order.
        Assert.Equal(
            [SettingsSectionCategory.Ai, SettingsSectionCategory.Assistant],
            CategoriesOf(new AiEditorViewModel(all)));
        // General is the app-plumbing catch-all: what Aurena hands to the desktop, automation retention and
        // outbound notifications — in the enum's declared order.
        Assert.Equal(
            [
                SettingsSectionCategory.OsIntegration, SettingsSectionCategory.Automation,
                SettingsSectionCategory.Notifications
            ],
            CategoriesOf(new GeneralEditorViewModel(all)));
    }

    [Fact]
    public void Sections_AreOrderedByCategoryThenTypeName()
    {
        // Two Assistant sections (distinct types) and one Ai section, deliberately out of order.
        var assistantB = new FakeSectionB(SettingsSectionCategory.Assistant);
        var assistantA = new FakeSectionA(SettingsSectionCategory.Assistant);
        var ai = new FakeSection(SettingsSectionCategory.Ai);

        var editor = new AiEditorViewModel([assistantB, assistantA, ai]);

        // Ai sorts before Assistant (enum order); within Assistant, by ordinal type name (A before B).
        Assert.Equal(new ISettingsSection[]
        {
            ai,
            assistantA,
            assistantB
        }, editor.Sections);
    }

    [Fact]
    public void OrderInCategory_FloatsASectionAboveItsByNamePeers()
    {
        // Three same-category sections; by type name alone the order would be A, B, C. C claims OrderInCategory
        // -1, so it leads its category regardless of the incidental by-name fallback.
        var a = new FakeSectionA(SettingsSectionCategory.Connectivity);
        var b = new FakeSectionB(SettingsSectionCategory.Connectivity);
        var c = new FakeSectionC(SettingsSectionCategory.Connectivity, -1);

        var editor = new ConnectivityEditorViewModel([a, b, c]);

        Assert.Equal(new ISettingsSection[]
        {
            c,
            a,
            b
        }, editor.Sections);
    }

    [Fact]
    public void ACategoryOnlyEditor_HasContentOnlyWhileSomethingContributesToIt()
    {
        // Connectivity is contributed entirely by plugins (Subsonic, Remote Web, scrobbling). Strip those and
        // the editor has nothing to show, so it must not claim a slot on the editor strip.
        Assert.False(new ConnectivityEditorViewModel([]).HasContent);

        // A section belonging to another editor's category is no reason for this one to appear.
        Assert.False(new ConnectivityEditorViewModel([new FakeSection(SettingsSectionCategory.Ai)]).HasContent);

        Assert.True(new ConnectivityEditorViewModel([new FakeSection(SettingsSectionCategory.Connectivity)]).HasContent);
    }

    [Fact]
    public void TheLibraryEditor_HasContent_EvenWithNothingContributed()
    {
        // Its scan / index / backup / deletion panel is host-owned and pinned, so the editor stands on its own
        // whether or not a plugin contributes a Library section.
        Assert.True(NewLibrary([]).HasContent);
    }

    [Fact]
    public async Task Initialise_RunsEveryOwnedSection_AndSkipsOthers()
    {
        var connectivity = new FakeSection(SettingsSectionCategory.Connectivity);
        var ai = new FakeSection(SettingsSectionCategory.Ai);

        // The Connectivity editor owns only the connectivity section; the AI one is filtered out entirely.
        var editor = new ConnectivityEditorViewModel([connectivity, ai]);
        await editor.InitialiseAsync();

        Assert.True(connectivity.Initialised);
        Assert.False(ai.Initialised);
    }

    private static LibraryEditorViewModel NewLibrary(IEnumerable<ISettingsSection> sections)
        => new(new IndexingSettingsViewModel(), new MediaScanSettingsViewModel(), new BackupSettingsViewModel(),
            new DeletionSettingsViewModel(), new LogsSettingsViewModel(), sections);

    private static IEnumerable<SettingsSectionCategory> CategoriesOf(SettingsSectionEditorViewModel editor)
        => editor.Sections.Select(s => s.Category);

    private class FakeSection(SettingsSectionCategory category, int orderInCategory = 0) : ISettingsSection
    {
        public bool Initialised { get; private set; }
        public SettingsSectionCategory Category => category;
        public int OrderInCategory => orderInCategory;
        public void Initialise() => Initialised = true;
    }

    private sealed class FakeSectionA(SettingsSectionCategory category) : FakeSection(category);

    private sealed class FakeSectionB(SettingsSectionCategory category) : FakeSection(category);

    private sealed class FakeSectionC(SettingsSectionCategory category, int orderInCategory)
        : FakeSection(category, orderInCategory);
}