// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Configuration;

public class VolumeSettings
{
    public const string SectionName = "Volume";

    /// <summary>The last user output level on a 0–1 scale.</summary>
    public float Level { get; set; } = 1f;

    /// <summary>Whether output was muted.</summary>
    public bool IsMuted { get; set; }
}
