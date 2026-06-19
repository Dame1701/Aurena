// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Reflection;

namespace Aurena;

internal sealed class AboutWindowViewModel
{
    public string Version { get; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public string Author => "Written by Damien Green";

    public string Copyright => "Copyright © 2025 Damien C Green. All rights reserved.";

    public string Tagline => "Own your music. Play it anywhere.";

    // Major third-party components bundled with Aurena and the licence each is distributed under.
    // Shown in the About box to satisfy attribution terms (esp. the LGPL/OFL components).
    public IReadOnlyList<CreditEntry> Credits { get; } =
    [
        new("Avalonia UI", "MIT License"),
        new("Semi.Avalonia theme", "MIT License"),
        new("Material.Icons.Avalonia", "MIT License"),
        new("ReactiveUI", "MIT License"),
        new("Xaml.Behaviors", "MIT License"),
        new(".NET & Entity Framework Core", "MIT License"),
        new("Serilog", "Apache License 2.0"),
        new("Lucene.NET", "Apache License 2.0"),
        new("SixLabors.ImageSharp", "Six Labors Split License"),
        new("TagLib#", "GNU LGPL v2.1"),
        new("GStreamer / gstreamer-sharp", "GNU LGPL v2.1"),
        new("Inter font", "SIL Open Font License 1.1"),
        new("IBM Plex Mono font", "SIL Open Font License 1.1"),
    ];
}

internal sealed record CreditEntry(string Component, string License);
