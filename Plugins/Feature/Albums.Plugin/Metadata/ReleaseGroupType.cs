// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

internal enum ReleaseGroupPrimaryType
{
    Unknown,
    Album,
    Single,
    EP,
    Broadcast,
    Other
}

internal enum ReleaseGroupSecondaryType
{
    Unknown,
    Compilation,
    Soundtrack,
    Spokenword,
    Interview,
    Audiobook,
    AudioDrama,
    Live,
    Remix,
    DJMix,
    MixtapeStreet,
    Demo,
    FieldRecording
}

internal static class ReleaseGroupTypeParser
{
    public static ReleaseGroupPrimaryType ParsePrimaryType(string value)
    {
        return value switch
        {
            "Album" => ReleaseGroupPrimaryType.Album,
            "Single" => ReleaseGroupPrimaryType.Single,
            "EP" => ReleaseGroupPrimaryType.EP,
            "Broadcast" => ReleaseGroupPrimaryType.Broadcast,
            "Other" => ReleaseGroupPrimaryType.Other,
            _ => ReleaseGroupPrimaryType.Unknown
        };
    }

    public static ReleaseGroupSecondaryType ParseSecondaryType(string value)
    {
        return value switch
        {
            "Compilation" => ReleaseGroupSecondaryType.Compilation,
            "Soundtrack" => ReleaseGroupSecondaryType.Soundtrack,
            "Spokenword" => ReleaseGroupSecondaryType.Spokenword,
            "Interview" => ReleaseGroupSecondaryType.Interview,
            "Audiobook" => ReleaseGroupSecondaryType.Audiobook,
            "Audio drama" => ReleaseGroupSecondaryType.AudioDrama,
            "Live" => ReleaseGroupSecondaryType.Live,
            "Remix" => ReleaseGroupSecondaryType.Remix,
            "DJ-mix" => ReleaseGroupSecondaryType.DJMix,
            "Mixtape/Street" => ReleaseGroupSecondaryType.MixtapeStreet,
            "Demo" => ReleaseGroupSecondaryType.Demo,
            "Field recording" => ReleaseGroupSecondaryType.FieldRecording,
            _ => ReleaseGroupSecondaryType.Unknown
        };
    }

    public static string ToDisplayName(this ReleaseGroupSecondaryType type)
    {
        return type switch
        {
            ReleaseGroupSecondaryType.AudioDrama => "Audio Drama",
            ReleaseGroupSecondaryType.DJMix => "DJ-Mix",
            ReleaseGroupSecondaryType.MixtapeStreet => "Mixtape/Street",
            ReleaseGroupSecondaryType.FieldRecording => "Field Recording",
            _ => type.ToString()
        };
    }
}