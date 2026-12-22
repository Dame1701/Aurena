// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

/// <summary>
///     App-level plumbing that doesn't belong to the collection, a server or the AI features: what Aurena hands
///     to the operating system (<see cref="SettingsSectionCategory.OsIntegration" />), background-workflow retention
///     (<see cref="SettingsSectionCategory.Automation" />) and outbound email
///     (<see cref="SettingsSectionCategory.Notifications" />). Keeps the familiar gear icon.
/// </summary>
public sealed class GeneralEditorViewModel : SettingsSectionEditorViewModel
{
    // Designer constructor
    internal GeneralEditorViewModel() : this([])
    {
    }

    internal GeneralEditorViewModel(IEnumerable<ISettingsSection> sections)
        : base(sections, SettingsSectionCategory.OsIntegration, SettingsSectionCategory.Automation,
            SettingsSectionCategory.Notifications)
    {
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
    public override string FriendlyName => "General";
    public override string EditorName => "General";
}