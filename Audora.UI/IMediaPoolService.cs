// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.UI;

public interface IMediaPoolService
{
    Task<List<MediaPoolItem>> GetAllAsync();
    Task<MediaPoolItem> AddAsync(string name, string rootPath, bool isDefault);
    Task UpdateAsync(MediaPoolItem item);
    Task DeleteAsync(Guid id);
    Task SetDefaultAsync(Guid id);
}
