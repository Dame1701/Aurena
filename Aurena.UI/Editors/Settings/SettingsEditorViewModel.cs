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
        new SubsonicSettingsViewModel(),
        new AudioMuseSettingsViewModel(),
        new RemoteApiSettingsViewModel(),
        new SmtpSettingsViewModel(),
        new IndexingSettingsViewModel(),
        [])
    {
    }

    internal SettingsEditorViewModel(
        SubsonicSettingsViewModel subsonic,
        AudioMuseSettingsViewModel audioMuse,
        RemoteApiSettingsViewModel remoteApi,
        SmtpSettingsViewModel smtp,
        IndexingSettingsViewModel indexing,
        IEnumerable<ISettingsSection> pluginSections)
    {
        Subsonic = subsonic;
        AudioMuse = audioMuse;
        RemoteApi = remoteApi;
        Smtp = smtp;
        Indexing = indexing;
        PluginSections = pluginSections.ToArray();
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.GearSix;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";

    internal SubsonicSettingsViewModel Subsonic { get; }
    internal AudioMuseSettingsViewModel AudioMuse { get; }
    internal RemoteApiSettingsViewModel RemoteApi { get; }
    internal SmtpSettingsViewModel Smtp { get; }
    internal IndexingSettingsViewModel Indexing { get; }
    internal IReadOnlyList<ISettingsSection> PluginSections { get; }

    public override Task InitialiseAsync()
    {
        AudioMuse.Initialise();
        Subsonic.Initialise();
        RemoteApi.Initialise();
        Smtp.Initialise();
        foreach (var section in PluginSections)
        {
            section.Initialise();
        }

        return Task.CompletedTask;
    }
}