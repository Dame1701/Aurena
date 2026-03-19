// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Ripper.Plugin.Models;

namespace Ripper.Plugin.Repository;

public class EncodingProfileRepository(EncodingProfileContext context)
{
    public async Task<List<EncodingProfile>> GetAllAsync()
    {
        await context.Database.EnsureCreatedAsync();
        return await context.EncodingProfiles.ToListAsync();
    }

    public async Task<EncodingProfile> AddAsync(EncodingProfile profile)
    {
        profile.Id = Guid.NewGuid();
        context.EncodingProfiles.Add(profile);
        await context.SaveChangesAsync();
        return profile;
    }

    public async Task UpdateAsync(EncodingProfile profile)
    {
        context.EncodingProfiles.Update(profile);
        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        var profile = await context.EncodingProfiles.FindAsync(id);
        if (profile is not null)
        {
            context.EncodingProfiles.Remove(profile);
            await context.SaveChangesAsync();
        }
    }
}
