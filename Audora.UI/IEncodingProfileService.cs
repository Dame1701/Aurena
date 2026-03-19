// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.UI;

public interface IEncodingProfileService
{
    Task<List<EncodingProfileItem>> GetAllAsync();
    Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data);
    Task UpdateAsync(EncodingProfileItem item);
    Task DeleteAsync(Guid id);
}
