// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class SubsonicSettings
{
    public const string SectionName = "SubsonicServer";

    public bool Enabled { get; set; } = false;

    public int Port { get; set; } = 4533;

    public string Username { get; set; } = "audora";

    public string Password { get; set; } = string.Empty;

    // OpenSubsonic apiKey-authentication token. When set, a client may authenticate with apiKey=<this>
    // instead of username+password/token. Generated in the settings editor and pasted into the client.
    public string ApiKey { get; set; } = string.Empty;
}