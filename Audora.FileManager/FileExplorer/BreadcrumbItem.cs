// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.FileManager.FileExplorer;

public record BreadcrumbItem(string Label, string? FullPath, MediaPool? Pool);