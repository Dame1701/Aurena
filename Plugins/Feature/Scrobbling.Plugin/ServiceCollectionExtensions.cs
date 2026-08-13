// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Scrobbling.Plugin.Data;
using Scrobbling.Plugin.Events;
using Scrobbling.Plugin.Scrobbling;
using Scrobbling.Plugin.Scrobbling.LastFm;
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddScrobbling(this IServiceCollection services)
    {
        // Settings: bind from appsettings.json and persist the plugin's own changed-event back to the same
        // section through the generic host pipeline (keeps the event a plugin-internal domain event).
        services
            .AddPluginSettings<ScrobblingSettings>(ScrobblingSettings.SectionName)
            .AddSettingsPersistence<ScrobblingSettingsChangedEvent>(ScrobblingSettings.SectionName, (e, s) =>
            {
                s["ListenBrainzEnabled"] = e.ListenBrainzEnabled;
                s["ListenBrainzApiRoot"] = e.ListenBrainzApiRoot;
                SetOrRemove(s, "ListenBrainzToken", e.ListenBrainzToken);

                s["LastFmEnabled"] = e.LastFmEnabled;
                SetOrRemove(s, "LastFmSessionKey", e.LastFmSessionKey);
                SetOrRemove(s, "LastFmUsername", e.LastFmUsername);
            });

        services.AddSingleton<ScrobbleConfigState>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddScrobbleHttpClient();
        services.AddRateLimiter(WellKnownRateLimits.ListenBrainz);
        services.AddRateLimiter(WellKnownRateLimits.LastFm);
        services.AddSingleton<ListenBrainzScrobbler>();
        services.AddSingleton<IScrobbler>(sp => sp.GetRequiredService<ListenBrainzScrobbler>());
        services.AddSingleton<LastFmScrobbler>();
        services.AddSingleton<IScrobbler>(sp => sp.GetRequiredService<LastFmScrobbler>());
        services.AddSingleton<LastFmConnector>();

        services.AddScrobbleDataServices();

        // The tracker owns the config lane (applies settings changes) as well as watching playback; the
        // flush service does all the network I/O. Both are hosted for the app's lifetime.
        services.AddSingleton<ScrobbleEligibilityTracker>();
        services.AddHostedService(sp => sp.GetRequiredService<ScrobbleEligibilityTracker>());
        services.AddHostedService<ScrobbleFlushService>();
        // Phone plays (Subsonic scrobble) go into the same durable outbox as local ones.
        services.AddHostedService<RemoteScrobbleRelay>();

        services.AddSingleton<ScrobblingSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<ScrobblingSettingsViewModel>());
    }

    private static void SetOrRemove(System.Text.Json.Nodes.JsonObject section, string key, string? value)
    {
        if (value is not null)
        {
            section[key] = value;
        }
        else
        {
            section.Remove(key);
        }
    }
}
