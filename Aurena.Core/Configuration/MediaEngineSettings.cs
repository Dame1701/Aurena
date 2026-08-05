// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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