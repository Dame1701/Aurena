// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    // Designer constructor
    internal SettingsEditorViewModel() : this(
        new AudioMuseSettingsViewModel(),
        new RemoteApiSettingsViewModel(),
        new SmtpSettingsViewModel(),
        new IndexingSettingsViewModel(),
        [])
    {
    }

    internal SettingsEditorViewModel(
        AudioMuseSettingsViewModel audioMuse,
        RemoteApiSettingsViewModel remoteApi,
        SmtpSettingsViewModel smtp,
        IndexingSettingsViewModel indexing,
        IEnumerable<ISettingsSection> pluginSections)
    {
        AudioMuse = audioMuse;
        RemoteApi = remoteApi;
        Smtp = smtp;
        Indexing = indexing;
        PluginSections = pluginSections.ToArray();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";

    internal AudioMuseSettingsViewModel AudioMuse { get; }
    internal RemoteApiSettingsViewModel RemoteApi { get; }
    internal SmtpSettingsViewModel Smtp { get; }
    internal IndexingSettingsViewModel Indexing { get; }
    internal IReadOnlyList<ISettingsSection> PluginSections { get; }

    public override Task InitialiseAsync()
    {
        AudioMuse.Initialise();
        RemoteApi.Initialise();
        Smtp.Initialise();
        foreach (var section in PluginSections)
        {
            section.Initialise();
        }

        return Task.CompletedTask;
    }
}