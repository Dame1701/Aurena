// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Tests;

public sealed class RetroTrackCollectionTests
{
    [Fact]
    public void OrderedTracks_groups_subsongs_by_file_then_orders_files_and_subsongs()
    {
        // Arrange — supplied out of order: a later file first, subsongs not in index order.
        var beachSubsong1 = Track("/hvsc/Beach.sid", 1);
        var beachSubsong0 = Track("/hvsc/Beach.sid", 0);
        var aceSubsong0 = Track("/hvsc/Ace.sid", 0);
        var collection = new RetroTrackCollection
        {
            SourceCollection = new RetroCollection
            {
                Tracks = [beachSubsong1, aceSubsong0, beachSubsong0]
            }
        };

        // Act
        var ordered = collection.OrderedTracks;

        // Assert — files alphabetical, subsongs within a file by index, a file's subsongs contiguous.
        Assert.Equal(new ITrack[]
        {
            aceSubsong0,
            beachSubsong0,
            beachSubsong1
        }, ordered);
    }

    [Fact]
    public void OrderedTracks_is_empty_when_no_source_collection()
    {
        // Arrange
        var collection = new RetroTrackCollection();

        // Act
        var ordered = collection.OrderedTracks;

        // Assert
        Assert.Empty(ordered);
    }

    private static RetroTrack Track(string filePath, int subsongIndex) =>
        new(filePath)
        {
            SubsongIndex = subsongIndex
        };
}