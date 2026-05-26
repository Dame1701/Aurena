// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Infrastructure.Services;

public interface ISettingsPersistenceContributor
{
    void Configure(ISettingsPersistenceService persistence);
}
