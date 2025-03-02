// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Media.Imaging;

namespace MusicPlayer.Infrastructure.Cache;

public sealed class ImageCache(int capacity) : Cache<Bitmap>(capacity);