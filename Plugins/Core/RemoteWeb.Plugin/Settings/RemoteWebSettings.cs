// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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