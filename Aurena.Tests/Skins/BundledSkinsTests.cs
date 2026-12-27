// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Skins;
using Aurena.Skins;
using Avalonia.Media;

namespace Aurena.Tests.Skins;

// Every skin that ships with the app must load cleanly: its manifest parses, every frame path is valid and every
// image it names exists. A bad path or a missing image only logs a warning at runtime and drops that piece, so
// without this a typo in a bundled skin would ship unnoticed.
public sealed class BundledSkinsTests
{
    public static TheoryData<string> BundledSkinNames()
    {
        var names = new TheoryData<string>();
        foreach (var dir in Directory.EnumerateDirectories(BundledSkinsDirectory()))
        {
            names.Add(Path.GetFileName(dir));
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(BundledSkinNames))]
    public void A_bundled_skin_manifest_loads(string skinName)
    {
        var (outcome, definition, error) = SkinService.ResolveSkin(BundledSkinsDirectory(), skinName);

        Assert.Null(error);
        Assert.Equal(SkinLoadOutcome.Loaded, outcome);
        Assert.NotNull(definition);
    }

    [Theory]
    [MemberData(nameof(BundledSkinNames))]
    public void Every_frame_path_of_a_bundled_skin_parses(string skinName)
    {
        var (_, definition, _) = SkinService.ResolveSkin(BundledSkinsDirectory(), skinName);

        foreach (var (name, path) in PanelBorders(definition!).SelectMany(FramePaths))
        {
            var ex = Record.Exception(() => PathGeometry.Parse(path));
            Assert.True(ex is null, $"{skinName}: '{name}' is not valid path data: {ex?.Message}");
        }
    }

    [Theory]
    [MemberData(nameof(BundledSkinNames))]
    public void Every_image_a_bundled_skin_names_exists(string skinName)
    {
        var folder = Path.Combine(BundledSkinsDirectory(), skinName);
        var (_, definition, _) = SkinService.ResolveSkin(BundledSkinsDirectory(), skinName);
        var surfaces = definition!.Surfaces;
        var images = new[] { surfaces?.Window, surfaces?.Editor, surfaces?.Tabs, surfaces?.Transport, surfaces?.Card, surfaces?.Dialog }
            .SelectMany(s => new[] { s?.Image, s?.ImageLight, s?.ImageDark })
            .Concat(PanelBorders(definition).SelectMany(b => new[] { b.Image?.Source, b.Image?.SourceLight }))
            .OfType<string>();

        foreach (var image in images)
        {
            Assert.True(File.Exists(Path.Combine(folder, image)), $"{skinName}: image '{image}' is missing");
        }
    }

    // Each panel's effective border, as the applier layers it over the skin-wide one.
    private static IEnumerable<SkinBorder> PanelBorders(SkinDefinition definition) =>
        new[] { definition.Borders?.Editor, definition.Borders?.Tabs, definition.Borders?.Transport }
            .Select(panel => SkinBorder.Layer(panel, definition.Border))
            .OfType<SkinBorder>();

    private static IEnumerable<(string Name, string Path)> FramePaths(SkinBorder border)
    {
        var named = new List<(string, string?)>
        {
            ("corner", border.Corner), ("cornerFill", border.CornerFill), ("edge", border.Edge),
            ("edgeFill", border.EdgeFill), ("accent", border.Accent), ("accentFill", border.AccentFill),
            ("pattern.line", border.Pattern?.Line), ("pattern.fill", border.Pattern?.Fill)
        };
        foreach (var (key, shape) in new[]
                 {
                     ("topLeft", border.Corners?.TopLeft), ("topRight", border.Corners?.TopRight),
                     ("bottomRight", border.Corners?.BottomRight), ("bottomLeft", border.Corners?.BottomLeft)
                 })
        {
            named.Add(($"corners.{key}.line", shape?.Line));
            named.Add(($"corners.{key}.fill", shape?.Fill));
        }

        return named.Where(n => n.Item2 is not null).Select(n => (n.Item1, n.Item2!));
    }

    // The bundled skins are copied to the build output beside the app, which is where the app reads them too.
    private static string BundledSkinsDirectory() => Path.Combine(AppContext.BaseDirectory, "Skins", "Bundled");
}
