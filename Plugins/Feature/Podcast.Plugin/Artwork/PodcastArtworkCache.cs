// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Security.Cryptography;
using System.Text;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Artwork;

internal sealed class PodcastArtworkCache(IHttpClientFactory httpClientFactory, ILogger<PodcastArtworkCache> logger) : IPodcastArtworkCache
{
    private readonly string _cacheDirectory = Path.Combine(AurenaPaths.DataDirectory, "Podcasts", ".artwork");

    public async Task<string?> GetLocalPathAsync(string? imageUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(_cacheDirectory);
            var path = Path.Combine(_cacheDirectory, BuildFileName(imageUrl));
            if (File.Exists(path))
            {
                return path;
            }

            var client = httpClientFactory.CreateClient(PodcastHttpClient.Name);
            await using (var source = await client.GetStreamAsync(imageUrl, cancellationToken))
            await using (var target = File.Create(path))
            {
                await source.CopyToAsync(target, cancellationToken);
            }

            return path;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[Podcast] Failed to cache artwork {ImageUrl}", imageUrl);
            return null;
        }
    }

    private static string BuildFileName(string imageUrl)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(imageUrl)));
        var extension = Path.GetExtension(new Uri(imageUrl).AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 5)
        {
            extension = ".jpg";
        }

        return hash + extension;
    }
}