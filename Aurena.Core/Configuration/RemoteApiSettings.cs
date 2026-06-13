// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Enums;

namespace Aurena.Core.Configuration;

public class RemoteApiSettings
{
    public const string SectionName = "RemoteApi";

    public bool Enabled { get; set; } = false;

    public int Port { get; set; } = 8989;

    public bool HttpsEnabled { get; set; } = false;

    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }

    public AppMode Mode { get; set; } = AppMode.Player;
}