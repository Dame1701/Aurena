// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Audora.Infrastructure.Converters;

public class PlaylistIdValueConverter() : ValueConverter<PlaylistId, Guid>(v => (Guid)v, v => (PlaylistId)v);