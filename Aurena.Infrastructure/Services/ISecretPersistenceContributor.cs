// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Services;

public interface ISecretPersistenceContributor
{
    void Configure(ISecretPersistenceService persistence);
}
