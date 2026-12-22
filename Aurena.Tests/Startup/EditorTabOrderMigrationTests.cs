// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Tests.Startup;

// The bottom editor strip's '|' divider markers live in Shell:EditorTabOrder, but nothing writes that key
// back at runtime — so a file seeded from a pre-marker build needs a one-time migration to the shipped
// default. These pin the decision matrix for when that migration fires (StartupBootstrap.LoadConfiguration
// applies it against the two on-disk files).
public class EditorTabOrderMigrationTests
{
    private const string MarkedDefault = "Retro,AudioProcessing,|,Settings,MediaPools,|,Connectivity,General";

    [Fact]
    public void Adopts_default_when_stored_value_predates_the_divider_markers()
    {
        var stored = "Retro,AudioProcessing,Settings,MediaPools,Connectivity,General";

        Assert.Equal(MarkedDefault, StartupBootstrap.MigrateEditorTabOrderValue(stored, MarkedDefault));
    }

    [Fact]
    public void Leaves_a_value_that_already_carries_markers_untouched()
    {
        // A file already on the new format (or one a user marked by hand) must not be clobbered.
        var stored = "Themes,|,Settings,General";

        Assert.Null(StartupBootstrap.MigrateEditorTabOrderValue(stored, MarkedDefault));
    }

    [Fact]
    public void Does_nothing_when_the_default_itself_has_no_markers()
    {
        var stored = "Retro,Settings,General";

        Assert.Null(StartupBootstrap.MigrateEditorTabOrderValue(stored, "Retro,Settings,General,Themes"));
    }

    [Fact]
    public void Does_nothing_when_the_stored_value_already_equals_the_default()
    {
        Assert.Null(StartupBootstrap.MigrateEditorTabOrderValue(MarkedDefault, MarkedDefault));
    }

    [Theory]
    [InlineData(null, MarkedDefault)]
    [InlineData("Retro,Settings", null)]
    [InlineData(null, null)]
    public void Does_nothing_when_either_value_is_absent(string? stored, string? shippedDefault)
    {
        Assert.Null(StartupBootstrap.MigrateEditorTabOrderValue(stored, shippedDefault));
    }
}