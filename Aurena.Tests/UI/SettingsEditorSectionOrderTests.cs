// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The General Settings editor orders its contributed sections by self-declared category (the enum's declared
// order is the on-screen group order), so niche features sink and related ones cluster — without the host
// naming any plugin. It also initialises every section on open.
public sealed class SettingsEditorSectionOrderTests
{
    [Fact]
    public void Sections_AreOrderedByCategoryThenTypeName()
    {
        // Given deliberately out-of-order sections spanning the category range...
        var notifications = new FakeSection(SettingsSectionCategory.Notifications);
        var assistant = new FakeSection(SettingsSectionCategory.Assistant);
        var library = new FakeSection(SettingsSectionCategory.Library);
        var connectivity = new FakeSection(SettingsSectionCategory.Connectivity);
        var ai = new FakeSection(SettingsSectionCategory.Ai);
        var automation = new FakeSection(SettingsSectionCategory.Automation);

        var vm = CreateViewModel(notifications, assistant, library, connectivity, ai, automation);

        // ...they come back grouped in the enum's declared order, niche (Notifications) last.
        Assert.Equal(
            new ISettingsSection[]
            {
                library,
                connectivity,
                automation,
                ai,
                assistant,
                notifications
            },
            vm.Sections);
    }

    [Fact]
    public async Task Initialise_RunsEverySection()
    {
        var a = new FakeSection(SettingsSectionCategory.Library);
        var b = new FakeSection(SettingsSectionCategory.Notifications);
        var vm = CreateViewModel(a, b);

        await vm.InitialiseAsync();

        Assert.True(a.Initialised);
        Assert.True(b.Initialised);
    }

    private static SettingsEditorViewModel CreateViewModel(params ISettingsSection[] sections)
        => new(new IndexingSettingsViewModel(), new MediaScanSettingsViewModel(), new BackupSettingsViewModel(),
            sections);

    private sealed class FakeSection(SettingsSectionCategory category) : ISettingsSection
    {
        public bool Initialised { get; private set; }
        public SettingsSectionCategory Category => category;
        public void Initialise() => Initialised = true;
    }
}