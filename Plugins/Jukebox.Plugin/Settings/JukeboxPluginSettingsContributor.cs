// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Services;
using Jukebox.Plugin.Events;

namespace Jukebox.Plugin.Settings;

public class JukeboxPluginSettingsContributor : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        persistence.Register<JukeboxSettingsChangedEvent>("Jukebox.Plugin", (e, s) =>
        {
            s["CooldownEnabled"] = e.CooldownEnabled;
            s["CooldownDurationSeconds"] = e.CooldownDurationSeconds;
        });
    }
}
