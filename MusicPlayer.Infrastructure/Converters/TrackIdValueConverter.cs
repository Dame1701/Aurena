// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MusicPlayer.Core.TypedIds;

namespace MusicPlayer.Infrastructure.Converters;

public class TrackIdValueConverter() : ValueConverter<TrackId, Guid>(v => (Guid)v, v => (TrackId)v);