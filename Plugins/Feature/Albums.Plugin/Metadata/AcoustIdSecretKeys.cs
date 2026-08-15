// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

// The ISecretStore key under which the AcoustID API key is stored. A stable string — changing it
// orphans the stored secret.
internal static class AcoustIdSecretKeys
{
    public const string ApiKey = "acoustid.apikey";
}
