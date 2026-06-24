// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace RemoteWeb.Plugin;

internal class RemoteWebSettings
{
    public const string SectionName = "RemoteWeb.Plugin";

    public bool Enabled { get; set; } = false;

    public int Port { get; set; } = 8989;

    public bool HttpsEnabled { get; set; } = false;

    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }
}
