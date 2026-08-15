// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Settings;

// The ISecretStore keys under which the plugin's PodcastIndex API credentials are stored. Stable
// strings — changing one orphans the stored secret.
internal static class PodcastSecretKeys
{
    public const string ApiKey = "podcast.apikey";
    public const string ApiSecret = "podcast.apisecret";
}
