// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Events;
using Audora.Infrastructure.Services;

namespace AudioTransformation.Plugin.CdRipper.Settings;

public class CdRipperSettingsContributor : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        persistence.Register<CdRipperSettingsChangedEvent>("AudioTransformation.Plugin:CdRipper", (e, s) =>
        {
            s["Device"] = e.Device;
            s["ParanoiaMode"] = e.ParanoiaMode.ToString();
        });
    }
}