// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Extensions;

namespace Aurena.Tests.Core;

// OrderByDirection is the shared asc/desc switch used across the sort paths. Thin, but it underpins
// the album/playlist ordering, so its direction handling is worth pinning.
public class EnumerableExtensionsTests
{
    [Fact]
    public void OrderByDirection_Ascending_SortsAscending()
    {
        // Arrange
        int[] values = [3, 1, 2];

        // Act
        var ordered = values.OrderByDirection(false, x => x);

        // Assert
        Assert.Equal([1, 2, 3], ordered);
    }

    [Fact]
    public void OrderByDirection_Descending_SortsDescending()
    {
        // Arrange
        int[] values = [3, 1, 2];

        // Act
        var ordered = values.OrderByDirection(true, x => x);

        // Assert
        Assert.Equal([3, 2, 1], ordered);
    }

    [Fact]
    public void OrderByDirection_WithComparer_AppliesComparer()
    {
        // Arrange
        string[] values = ["b", "A", "c"];

        // Act
        var ordered = values.OrderByDirection(false, x => x, StringComparer.Ordinal);

        // Assert — ordinal puts uppercase 'A' (0x41) before lowercase letters; a culture-aware sort would not.
        Assert.Equal(["A", "b", "c"], ordered);
    }

    [Fact]
    public void OrderByDirection_WithComparer_Descending_ReversesComparer()
    {
        // Arrange
        string[] values = ["b", "A", "c"];

        // Act
        var ordered = values.OrderByDirection(true, x => x, StringComparer.Ordinal);

        // Assert
        Assert.Equal(["c", "b", "A"], ordered);
    }
}