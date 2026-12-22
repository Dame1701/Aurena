// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace AudioTransformation.Plugin.Data.Repository;

// Write methods stage; caller commits via IUnitOfWork<EncodingProfileContext>.
internal class EncodingProfileRepository(EncodingProfileContext context)
{
    public async Task<List<EncodingProfile>> GetAllAsync()
        => await context.EncodingProfiles.ToListAsync();

    public async Task<EncodingProfile?> FindAsync(Guid id)
        => await context.EncodingProfiles.FindAsync(id);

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