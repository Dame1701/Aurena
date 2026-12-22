// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;

namespace Aurena;

internal sealed class AboutWindowViewModel
{
    public string Version { get; } = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "--";

    public string Author => "Written by Damien Green";

    public string Copyright => "Copyright © 2025-2026 Damien C Green. Free software under the GNU GPL v3 or later.";

    public string Tagline => "Own your music. Play it anywhere.";

    // Major third-party components bundled with Aurena and the licence each is distributed under.
    // Shown in the About box to satisfy attribution terms (esp. the LGPL/OFL components). Each
    // component name links to its project repository (NostalgicPlayer to its site, per its credit).
    public IReadOnlyList<CreditEntry> Credits { get; } =
    [
        new("Avalonia UI", "MIT License", new Uri("https://github.com/AvaloniaUI/Avalonia")),
        new("Semi.Avalonia theme", "MIT License", new Uri("https://github.com/irihitech/Semi.Avalonia")),
        new("Material.Icons.Avalonia", "MIT License", new Uri("https://github.com/AvaloniaUtils/Material.Icons.Avalonia")),
        new("ReactiveUI", "MIT License", new Uri("https://github.com/reactiveui/ReactiveUI")),
        new("Xaml.Behaviors", "MIT License", new Uri("https://github.com/wieslawsoltes/Xaml.Behaviors")),
        new(".NET & Entity Framework Core", "MIT License", new Uri("https://github.com/dotnet/efcore")),
        new("Serilog", "Apache License 2.0", new Uri("https://github.com/serilog/serilog")),
        new("OpenTelemetry .NET", "Apache License 2.0", new Uri("https://opentelemetry.io/")),
        new("Lucene.NET", "Apache License 2.0", new Uri("https://github.com/apache/lucenenet")),
        new("SQLitePCLRaw (SQLite)", "Apache License 2.0", new Uri("https://github.com/ericsink/SQLitePCL.raw")),
        new("Model Context Protocol C# SDK", "Apache License 2.0", new Uri("https://github.com/modelcontextprotocol/csharp-sdk")),
        new("SixLabors.ImageSharp", "Six Labors Split License", new Uri("https://github.com/SixLabors/ImageSharp")),
        new("MailKit / MimeKit", "MIT License", new Uri("https://github.com/jstedfast/MailKit")),
        new("QRCoder", "MIT License", new Uri("https://github.com/codebude/QRCoder")),
        new("Git Credential Manager", "MIT License", new Uri("https://github.com/git-ecosystem/git-credential-manager")),
        new("RetroSound.Ayumi (AY emulation)", "MIT License", new Uri("https://github.com/skodapilot/RetroSound")),
        new("ASAP (Atari 8-bit playback)", "GNU GPL v2 or later", new Uri("https://asap.sourceforge.net/")),
        new("NostalgicPlayer (retro module playback)", "MIT License", new Uri("https://github.com/neumatho/NostalgicPlayer")),
        new("TagLib#", "GNU LGPL v2.1", new Uri("https://github.com/mono/taglib-sharp")),
        new("GStreamer / gstreamer-sharp", "GNU LGPL v2.1", new Uri("https://gstreamer.freedesktop.org/")),
        new("Inter font", "SIL Open Font License 1.1", new Uri("https://github.com/rsms/inter")),
        new("IBM Plex Mono font", "SIL Open Font License 1.1", new Uri("https://github.com/IBM/plex"))
    ];
}

internal sealed record CreditEntry(string Component, string License, Uri Url);