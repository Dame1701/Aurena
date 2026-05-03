// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;

namespace Audora.FileManager.FileExplorer;

public record BreadcrumbItem(string Label, string? FullPath, MediaPoolItem? Pool);