// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace RetroFormats.Plugin.Data.Repository;

internal class TrackIdValueConverter() : ValueConverter<TrackId, Guid>(v => (Guid)v, v => (TrackId)v);