// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Icons;
using Material.Icons;

namespace Aurena.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    // Designer constructor
    public SettingsEditorViewModel() : this(
        new SubsonicSettingsViewModel(),
        new AudioMuseSettingsViewModel(),
        new RemoteApiSettingsViewModel(),
        new SmtpSettingsViewModel())
    {
    }

    public SettingsEditorViewModel(
        SubsonicSettingsViewModel subsonic,
        AudioMuseSettingsViewModel audioMuse,
        RemoteApiSettingsViewModel remoteApi,
        SmtpSettingsViewModel smtp)
    {
        Subsonic = subsonic;
        AudioMuse = audioMuse;
        RemoteApi = remoteApi;
        Smtp = smtp;
    }

    public override IconDescriptor Icon => MaterialIconKind.Cog;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";
    public override double MinWidth => 660;

    public SubsonicSettingsViewModel Subsonic { get; }
    public AudioMuseSettingsViewModel AudioMuse { get; }
    public RemoteApiSettingsViewModel RemoteApi { get; }
    public SmtpSettingsViewModel Smtp { get; }

    public override Task InitialiseAsync()
    {
        AudioMuse.Initialise();
        Subsonic.Initialise();
        RemoteApi.Initialise();
        Smtp.Initialise();
        return Task.CompletedTask;
    }
}