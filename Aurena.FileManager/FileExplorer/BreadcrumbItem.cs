// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;

namespace Aurena.FileManager.FileExplorer;

public record BreadcrumbItem(string Label, string? FullPath, MediaPool? Pool);