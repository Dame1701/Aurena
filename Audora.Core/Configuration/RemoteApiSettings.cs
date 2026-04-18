// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class RemoteApiSettings
{
    public const string SectionName = "RemoteApi";

    public bool Enabled { get; set; } = false;

    public int Port { get; set; } = 8989;
}
