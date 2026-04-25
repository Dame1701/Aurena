// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Icons;
using Material.Icons;

namespace Audora.UI.Editors;

public class SettingsEditorViewModel : EditorViewModel
{
    // Designer constructor
    public SettingsEditorViewModel() : this(
        new VuMeterSettingsViewModel(),
        new SubsonicSettingsViewModel(),
        new AudioMuseSettingsViewModel(),
        new RemoteApiSettingsViewModel(),
        new SmtpSettingsViewModel())
    {
    }

    public SettingsEditorViewModel(
        VuMeterSettingsViewModel vuMeter,
        SubsonicSettingsViewModel subsonic,
        AudioMuseSettingsViewModel audioMuse,
        RemoteApiSettingsViewModel remoteApi,
        SmtpSettingsViewModel smtp)
    {
        VuMeter = vuMeter;
        Subsonic = subsonic;
        AudioMuse = audioMuse;
        RemoteApi = remoteApi;
        Smtp = smtp;
    }

    public override IconDescriptor Icon => MaterialIconKind.Cog;
    public override string FriendlyName => "Settings";
    public override string EditorName => "Settings";
    public override double MinWidth => 660;

    public VuMeterSettingsViewModel VuMeter { get; }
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
