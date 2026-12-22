// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data;
using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.Configuration;

namespace Albums.Plugin.Albums;

// The grid's persisted sort choice. One reader of the configuration keys and one writer (RegisterPlugin's
// persistence mapping) so the view-model and the query service cannot disagree about what is stored.
internal sealed record AlbumSortPreferences(AlbumSortMode Mode, bool Descending)
{
    public const string Section = "Album.Plugin";
    public const string ModeKey = "SortMode";
    public const string DescendingKey = "SortDescending";

    public static AlbumSortPreferences From(IConfiguration configuration)
        => new(
            AlbumSortKey.ParseMode(configuration[$"{Section}:{ModeKey}"]),
            bool.TryParse(configuration[$"{Section}:{DescendingKey}"], out var descending) && descending);
}
