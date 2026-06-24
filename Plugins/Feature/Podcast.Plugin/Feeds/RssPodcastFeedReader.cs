// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Xml.Linq;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using Podcast.Plugin.Data.Models;

using Podcast.Plugin.Shared;

namespace Podcast.Plugin.Feeds;

internal sealed class RssPodcastFeedReader : IPodcastFeedReader
{
    private static readonly XNamespace Itunes = "http://www.itunes.com/dtds/podcast-1.0.dtd";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<RssPodcastFeedReader> _logger;

    public RssPodcastFeedReader(IHttpClientFactory httpClientFactory, ILogger<RssPodcastFeedReader> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<PodcastFeed?> ReadAsync(string feedUrl, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient(PodcastHttpClient.Name);
            await using var stream = await client.GetStreamAsync(feedUrl, cancellationToken);
            var document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);

            var channel = document.Root?.Element("channel");
            if (channel is null)
            {
                _logger.LogWarning("[Podcast] Feed has no <channel>: {FeedUrl}", feedUrl);
                return null;
            }

            return ParseChannel(channel, feedUrl);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "[Podcast] Failed to read feed {FeedUrl}", feedUrl);
            return null;
        }
    }

    internal static PodcastFeed ParseChannel(XElement channel, string feedUrl)
    {
        var feed = new PodcastFeed
        {
            FeedUrl = feedUrl,
            Name = (string?)channel.Element("title") ?? "Unknown Podcast",
            Artist = (string?)channel.Element(Itunes + "author") ?? string.Empty,
            Description = (string?)channel.Element("description"),
            ImageUrl = ReadImageUrl(channel),
            Category = (string?)channel.Element(Itunes + "category")?.Attribute("text"),
            LastBuildDate = ParseDate((string?)channel.Element("lastBuildDate"))
        };

        var index = 0;
        foreach (var item in channel.Elements("item"))
        {
            var episode = ParseItem(item, index);
            if (episode is not null)
            {
                feed.Episodes.Add(episode);
                index++;
            }
        }

        return feed;
    }

    private static PodcastEpisode? ParseItem(XElement item, int index)
    {
        var enclosureUrl = (string?)item.Element("enclosure")?.Attribute("url");
        if (string.IsNullOrWhiteSpace(enclosureUrl))
        {
            return null;
        }

        var title = (string?)item.Element("title") ?? "Untitled Episode";
        var guid = (string?)item.Element("guid");

        return new PodcastEpisode
        {
            EpisodeGuid = guid.OrFallback(enclosureUrl),
            Name = title,
            Index = index,
            Duration = ParseDuration((string?)item.Element(Itunes + "duration")),
            EnclosureUrl = enclosureUrl,
            PublishedAt = ParseDate((string?)item.Element("pubDate")) ?? default,
            Description = (string?)item.Element(Itunes + "summary") ?? (string?)item.Element("description")
        };
    }

    private static string? ReadImageUrl(XElement channel)
    {
        var itunesImage = (string?)channel.Element(Itunes + "image")?.Attribute("href");
        if (!string.IsNullOrWhiteSpace(itunesImage))
        {
            return itunesImage;
        }

        return (string?)channel.Element("image")?.Element("url");
    }

    private static DateTimeOffset? ParseDate(string? raw)
    {
        return DateTimeOffset.TryParse(raw, out var value) ? value : null;
    }

    private static TimeSpan ParseDuration(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return TimeSpan.Zero;
        }

        raw = raw.Trim();

        if (!raw.Contains(':'))
        {
            return double.TryParse(raw, out var totalSeconds) ? TimeSpan.FromSeconds(totalSeconds) : TimeSpan.Zero;
        }

        var parts = raw.Split(':');
        if (parts.Any(p => !int.TryParse(p, out _)))
        {
            return TimeSpan.Zero;
        }

        var numbers = parts.Select(int.Parse).ToArray();
        return numbers.Length switch
        {
            3 => new TimeSpan(numbers[0], numbers[1], numbers[2]),
            2 => new TimeSpan(0, numbers[0], numbers[1]),
            1 => TimeSpan.FromSeconds(numbers[0]),
            _ => TimeSpan.Zero
        };
    }
}