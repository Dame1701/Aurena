// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.Core;

public interface IMediaPoolRepository
{
    Task<List<MediaPool>> GetAllAsync();

    Task<MediaPool?> GetByIdAsync(Guid id);

    Task AddAsync(MediaPool pool);

    Task UpdateAsync(MediaPool pool);

    Task DeleteAsync(Guid id);
    
    Task SetDefaultAsync(Guid id);
    
    Task<string> ResolvePathAsync(Guid mediaPoolId, string path);
}