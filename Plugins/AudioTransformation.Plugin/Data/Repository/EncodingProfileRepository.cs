// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace AudioTransformation.Plugin.Data.Repository;

// Write methods stage; caller commits via IUnitOfWork<EncodingProfileContext>.
internal class EncodingProfileRepository(EncodingProfileContext context)
{
    public async Task<List<EncodingProfile>> GetAllAsync()
    {
        return await context.EncodingProfiles.ToListAsync();
    }

    public EncodingProfile Add(EncodingProfile profile)
    {
        profile.Id = Guid.NewGuid();
        context.EncodingProfiles.Add(profile);
        return profile;
    }

    public void Update(EncodingProfile profile)
    {
        context.EncodingProfiles.Update(profile);
    }

    public async Task DeleteAsync(Guid id)
    {
        var profile = await context.EncodingProfiles.FindAsync(id);
        if (profile is not null)
        {
            context.EncodingProfiles.Remove(profile);
        }
    }
}