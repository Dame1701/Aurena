// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore.Design;

namespace AudioTransformation.Plugin.Data.Repository;

internal class EncodingProfileContextDesignTimeFactory : IDesignTimeDbContextFactory<EncodingProfileContext>
{
    public EncodingProfileContext CreateDbContext(string[] args)
        => new();
}