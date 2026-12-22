// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Aurena.Tests.UI;

// A plugin's absence removes functionality, never correctness: an editor whose only content is contributed
// (the category-mapped settings editors) must take its icon off the strip with its contributors, rather than
// leaving a live icon in front of an empty panel. The host decides this generically, via HasContent — it
// never names an editor or a plugin.
public sealed class EditorsHostViewModelTests
{
    [Fact]
    public void EditorsWithNoContent_AreKeptOffTheStrip()
    {
        var empty = new FakeEditor("Connectivity", false);
        var filled = new FakeEditor("Ai", true);

        var host = CreateHost([empty, filled]);

        Assert.Equal([filled], host.AvailableEditors);
        Assert.DoesNotContain(
            host.SettingsEditorGroups.SelectMany(g => g.Editors),
            e => e.EditorName == "Connectivity");
    }

    [Fact]
    public void AnEditorWithNoContent_CannotBeOpenedOrRestored()
    {
        var empty = new FakeEditor("Connectivity", false);
        var filled = new FakeEditor("Ai", true);

        // The persisted last-selected tab names the now-contentless editor; the host must fall back rather
        // than select an editor it isn't showing.
        var host = CreateHost([empty, filled], new Dictionary<string, string?>
        {
            ["Shell:LastSelectedEditorTab"] = "Connectivity"
        });

        Assert.Equal(filled, host.SelectedEditor);
    }

    private static EditorsHostViewModel CreateHost(
        EditorViewModel[] editors, Dictionary<string, string?>? settings = null)
        => new(
            new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build(),
            new SyncBus(),
            new ImmediateDispatcher(),
            Substitute.For<ISkinService>(),
            editors);

    private sealed class FakeEditor(string name, bool hasContent) : EditorViewModel(new ImmediateDispatcher())
    {
        public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
        public override string FriendlyName => name;
        public override string EditorName => name;
        public override bool HasContent => hasContent;
    }
}
