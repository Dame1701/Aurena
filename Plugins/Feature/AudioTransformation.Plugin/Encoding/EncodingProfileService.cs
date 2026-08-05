// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Data.Repository;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Encoding;

internal class EncodingProfileService(
    IServiceScopeFactory scopeFactory,
    IEnumerable<IEncodingFormatDescriptor> formatDescriptors) : IEncodingProfileService
{
    // The single definition; it was previously written out at three call sites, which had drifted.
    //
    // No fallback, deliberately. Every fallback here is a lie of some kind: the enum name is wrong for AAC
    // (whose descriptor says "m4a"), and pairing a "wav" name with the encoder's old wavenc substitution was
    // honest about the bytes only by silently giving someone a WAV when they asked for MP3. A missing
    // descriptor means we cannot honour the requested format at all, so nothing downstream should be handed
    // a name to proceed with.
    //
    // Unreachable today — every EncodingFormat value has a registered descriptor — so this is the guard that
    // fires if a format is ever added without one.
    public string FileExtensionFor(EncodingProfileItem profile) =>
        DescriptorFor(profile).FileExtension;

    public string StreamingFileExtensionFor(EncodingProfileItem profile) =>
        DescriptorFor(profile).StreamingFileExtension;

    private IEncodingFormatDescriptor DescriptorFor(EncodingProfileItem profile) =>
        formatDescriptors.FirstOrDefault(d => d.Format == profile.Format)
        ?? throw new InvalidOperationException(
            $"No encoding format descriptor is registered for {profile.Format}.");

    public async Task<List<EncodingProfileItem>> GetAllAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<EncodingProfileRepository>();
        var profiles = await repo.GetAllAsync();
        return profiles.Select(ToItem).ToList();
    }

    public async Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<EncodingProfileRepository>();
        var profile = new EncodingProfile
        {
            Name = name,
            Format = format,
            Data = data
        };
        var added = repo.Add(profile);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<EncodingProfileContext>>().SaveChangesAsync();
        return ToItem(added);
    }

    public async Task UpdateAsync(EncodingProfileItem item)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<EncodingProfileRepository>();
        var profile = new EncodingProfile
        {
            Id = item.Id,
            Name = item.Name,
            Format = item.Format,
            Data = item.Data
        };
        repo.Update(profile);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<EncodingProfileContext>>().SaveChangesAsync();
    }

    public async Task DeleteAsync(Guid id)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<EncodingProfileRepository>();
        await repo.DeleteAsync(id);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<EncodingProfileContext>>().SaveChangesAsync();
    }

    private static EncodingProfileItem ToItem(EncodingProfile profile)
        => new()
        {
            Id = profile.Id,
            Name = profile.Name,
            Format = profile.Format,
            Data = profile.Data
        };
}