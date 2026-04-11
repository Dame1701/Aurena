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
}
