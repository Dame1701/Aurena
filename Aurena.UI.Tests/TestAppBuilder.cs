// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using ReactiveUI.Avalonia;
using Semi.Avalonia;

[assembly: AvaloniaTestApplication(typeof(Aurena.UI.Tests.TestAppBuilder))]

namespace Aurena.UI.Tests;

// The headless app these tests run in. Deliberately NOT the real App: that boots the DI container, the
// database and the plugin host, none of which a style needs. What it does carry is the one thing under
// test — Aurena's own style sheet — over a stock theme, so a rule is asserted exactly as the app applies
// it rather than as the test re-declares it.
public sealed class TestApp : Application
{
    public override void Initialize()
    {
        // The size and typography tokens the real App declares. Aurena.axaml's control styles resolve
        // them as StaticResource, so the style sheet will not even load without them — supplied here as
        // the numbers rather than by reaching into App, which would drag the whole host in with it.
        foreach (var (key, value) in Tokens)
        {
            Resources.Add(key, value);
        }

        // The app's own style stack, in the app's own order — Aurena's styles, then Semi over the top,
        // then the overrides that have to beat Semi. Order is the whole question for a rule that says
        // "every control": a test over a different theme, or the same styles in a different order, can
        // pass while the app does the opposite. (It did: these fades were green over FluentTheme and
        // dead in the app.)
        Styles.Add(new StyleInclude(new Uri("avares://Aurena.UI/Themes/Aurena.axaml"))
        {
            Source = new Uri("avares://Aurena.UI/Themes/Aurena.axaml")
        });
        Styles.Add(new SemiTheme());
        Styles.Add(new StyleInclude(new Uri("avares://Aurena.UI/Themes/SemiThemeOverrides.axaml"))
        {
            Source = new Uri("avares://Aurena.UI/Themes/SemiThemeOverrides.axaml")
        });
    }

    private static readonly (string Key, double Value)[] Tokens =
    [
        ("TitleTextRegular", 24d), ("SubtitleTextRegular", 20d), ("HeadingTextRegular", 16d),
        ("BodyTextRegular", 13d), ("LabelTextRegular", 12d), ("CaptionTextRegular", 11d),
        ("DescriptionTextRegular", 10d), ("MicroTextRegular", 9d),
        ("BodyTextMono", 13d), ("LabelTextMono", 12d), ("CaptionTextMono", 11d),
        ("TrackNumberColumnWidth", 39d), ("TileTitleTextRegular", 14d),
        ("StandardControlHeight", 35d), ("AurenaGridArtworkOpacity", 1d),
        ("IconSizeExtraSmall", 9d), ("IconSizeSmall", 12d), ("IconSizeMedium", 15d),
        ("IconSizeLarge", 19d), ("IconSizeExtraLarge", 48d), ("IconSizeHuge", 80d)
    ];
}

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        // UseReactiveUI, because the editor views derive from ReactiveUserControl and its constructor
        // asks ReactiveUI how to detect activation — without the Avalonia integration registered, every
        // real view throws before it can be shown.
        => AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions())
            .UseReactiveUI(_ => { });
}
