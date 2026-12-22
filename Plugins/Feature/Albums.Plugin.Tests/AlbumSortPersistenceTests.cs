// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Tests;

// The grid's sort choice is persisted by the name of its AlbumSortMode and read back through the same
// type, so the stored value and the in-memory mode cannot drift apart.
public sealed class AlbumSortPersistenceTests
{
    [Theory]
    [InlineData(AlbumSortMode.Album)]
    [InlineData(AlbumSortMode.Artist)]
    [InlineData(AlbumSortMode.Year)]
    [InlineData(AlbumSortMode.DateAdded)]
    public void SortChange_IsWrittenByModeName_AndReadBackAsTheSameMode(AlbumSortMode mode)
    {
        // Arrange
        var services = new ServiceCollection();
        new RegisterPlugin().RegisterServices(services);
        var probe = SettingsPersistenceProbe.From(services);

        // Act
        var (section, json) = probe.Apply(new AlbumSortChangedEvent(mode, true));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{section}:SortMode"] = (string)json["SortMode"]!,
                [$"{section}:SortDescending"] = ((bool)json["SortDescending"]!).ToString()
            })
            .Build();

        // Assert
        Assert.Equal(new AlbumSortPreferences(mode, true), AlbumSortPreferences.From(configuration));
    }
}
