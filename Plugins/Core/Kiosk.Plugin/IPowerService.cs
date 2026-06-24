// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Kiosk.Plugin;

internal interface IPowerService
{
    void Reboot();
    void Shutdown();
}