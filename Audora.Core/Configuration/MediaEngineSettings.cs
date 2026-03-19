// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Configuration;

public class MediaEngineSettings
{
    public const string SectionName = "MediaEngine";

    /// <summary>
    ///     The media engine to use: "VLC" or "GStreamer"
    /// </summary>
    public string Engine { get; set; } = "VLC";
}

public enum MediaEngineType
{
    VLC,
    GStreamer
}