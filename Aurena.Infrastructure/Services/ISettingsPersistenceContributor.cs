// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Infrastructure.Services;

public interface ISettingsPersistenceContributor
{
    void Configure(ISettingsPersistenceService persistence);
}