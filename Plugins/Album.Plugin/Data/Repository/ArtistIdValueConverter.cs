// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Album.Plugin.Data.Repository;

public class ArtistIdValueConverter() : ValueConverter<ArtistId, Guid>(v => (Guid)v, v => (ArtistId)v);