// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
    private readonly EncodingFormats _formats = new(formatDescriptors);

    public string FileExtensionFor(EncodingProfileItem profile) =>
        _formats.For(profile.Format).FileExtension;

    public string StreamingFileExtensionFor(EncodingProfileItem profile) =>
        _formats.For(profile.Format).StreamingFileExtension;

    public string StreamingContentTypeFor(EncodingProfileItem profile) =>
        _formats.For(profile.Format).StreamingContentType;

    public async Task<EncodingProfileItem?> FindAsync(Guid id)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<EncodingProfileRepository>();
        var profile = await repo.FindAsync(id);
        return profile is null ? null : ToItem(profile);
    }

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