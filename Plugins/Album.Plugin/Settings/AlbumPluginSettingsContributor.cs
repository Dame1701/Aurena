// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Audora.Infrastructure.Services;

namespace Album.Plugin.Settings;

public class AlbumPluginSettingsContributor : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        persistence.Register<AlbumSortChangedEvent>("Album.Plugin", (e, s) =>
        {
            s["SortMode"] = e.SortMode;
            s["SortDescending"] = e.SortDescending;
        });

        persistence.Register<MediaScanSettingsChangedEvent>("Album.Plugin:AcoustId", (e, s) =>
        {
            s["ApiKey"] = e.ApiKey;
            s["MinimumConfidence"] = e.MinimumConfidence;
        });
    }
}
