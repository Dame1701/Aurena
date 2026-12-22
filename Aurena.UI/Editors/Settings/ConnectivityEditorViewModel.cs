// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

/// <summary>
///     Talking to the outside world: the built-in web server, the Subsonic server and scrobbling — every
///     contributed <see cref="SettingsSectionCategory.Connectivity" /> section.
/// </summary>
public sealed class ConnectivityEditorViewModel : SettingsSectionEditorViewModel
{
    // Designer constructor
    internal ConnectivityEditorViewModel() : this([])
    {
    }

    internal ConnectivityEditorViewModel(IEnumerable<ISettingsSection> sections)
        : base(sections, SettingsSectionCategory.Connectivity)
    {
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.ShareNetwork;
    public override string FriendlyName => "Servers & Sharing";
    public override string EditorName => "Connectivity";
}