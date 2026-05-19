// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Design;

namespace AudioTransformation.Plugin.Data.Repository;

public class EncodingProfileContextDesignTimeFactory : IDesignTimeDbContextFactory<EncodingProfileContext>
{
    public EncodingProfileContext CreateDbContext(string[] args)
    {
        return new EncodingProfileContext();
    }
}
