// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin;

internal class SubsonicSettings
{
    public const string SectionName = "Subsonic.Plugin";

    public bool Enabled { get; set; } = false;

    public int Port { get; set; } = 4533;

    public string Username { get; set; } = "aurena";

    public string Password { get; set; } = string.Empty;

    // OpenSubsonic apiKey-authentication token. When set, a client may authenticate with apiKey=<this>
    // instead of username+password/token. Generated in the settings editor and pasted into the client.
    public string ApiKey { get; set; } = string.Empty;

    // The encoding profile a stream is transcoded into when the client can't play the native format.
    // Guid.Empty (the default) means "off" — stream the original file, as before. The chosen profile is one
    // of the user's audio-transformation encoding profiles; the id is resolved against IStreamTranscoder.
    public Guid StreamingProfileId { get; set; } = Guid.Empty;
}