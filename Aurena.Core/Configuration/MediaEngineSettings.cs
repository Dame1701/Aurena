// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

public class MediaEngineSettings
{
    public const string SectionName = "MediaEngine";

    public string Engine { get; set; } = "GStreamer";
}

public enum MediaEngineType
{
    GStreamer
}