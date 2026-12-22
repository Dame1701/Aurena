// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Kiosk.Plugin;

internal interface IPowerService
{
    void Reboot();
    void Shutdown();
}