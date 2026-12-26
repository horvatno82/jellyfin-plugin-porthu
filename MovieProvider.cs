using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Jellyfin.Data.Enums;

using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.PortHu;

public sealed class MovieProvider :
    IRemoteMetadataProvider<Movie, MovieInfo>
{
    private const string ProviderKey = "PortHu";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PortHuClient _client;

    public MovieProvider(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
        _client = new PortHuClient(httpClientFactory);
    }

    public string Name => "Port.hu";

    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(
        MovieInfo searchInfo,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(searchInfo.Name))
        {
            return Array.Empty<RemoteSearchResult>();
        }

        var movies = await _client.SearchAsync(
            searchInfo.Name,
            cancellationToken);

        var results = new List<RemoteSearchResult>();

        foreach (var movie in movies)
        {
            if (string.IsNullOrWhiteSpace(movie.Id) ||
                string.IsNullOrWhiteSpace(movie.Title))
            {
                continue;
            }

            results.Add(new RemoteSearchResult
            {
                Name = movie.Title,
                ProductionYear = movie.Year,
                ImageUrl = movie.PosterUrl,
                ProviderIds = new Dictionary<string, string>
                {
                    [ProviderKey] = movie.Id
                }
            });
        }

        return results;
    }

    public async Task<MetadataResult<Movie>> GetMetadata(
        MovieInfo info,
        CancellationToken cancellationToken)
    {
        string? id = null;
        PortHuMovie? searchMatch = null;

        if (info.ProviderIds != null)
        {
            info.ProviderIds.TryGetValue(
                ProviderKey,
                out id);
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            if (string.IsNullOrWhiteSpace(info.Name))
            {
                return new MetadataResult<Movie>();
            }

            var matches = await _client.SearchAsync(
                info.Name,
                cancellationToken);

            var exactMatches = matches
                .Where(movie =>
                    string.Equals(
                        movie.Title,
                        info.Name,
                        StringComparison.OrdinalIgnoreCase)
                    &&
                    (!info.Year.HasValue ||
                     movie.Year == info.Year))
                .ToList();

            if (exactMatches.Count != 1)
            {
                return new MetadataResult<Movie>();
            }

            searchMatch = exactMatches[0];
            id = searchMatch.Id;
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            return new MetadataResult<Movie>();
        }

        var details = await _client.GetMovieAsync(
            id,
            cancellationToken);

        if (details == null ||
            string.IsNullOrWhiteSpace(details.Title))
        {
            return new MetadataResult<Movie>();
        }

        var item = new Movie
        {
            Name = details.Title,
            Overview = details.Overview,
            ProductionYear =
                details.Year ?? searchMatch?.Year,

            ProviderIds = new Dictionary<string, string>
            {
                [ProviderKey] = id
            }
        };

        if (details.RuntimeMinutes.HasValue &&
            details.RuntimeMinutes.Value > 0)
        {
            item.RunTimeTicks = TimeSpan.FromMinutes(
                details.RuntimeMinutes.Value).Ticks;
        }

        if (!string.IsNullOrWhiteSpace(details.Genre))
        {
            item.Genres = new[] { details.Genre };
        }

        var people = new List<PersonInfo>();

        foreach (var actor in details.Actors)
        {
            if (string.IsNullOrWhiteSpace(actor))
            {
                continue;
            }

            people.Add(new PersonInfo
            {
                Name = actor,
                Type = PersonKind.Actor
            });
        }

        foreach (var director in details.Directors)
        {
            if (string.IsNullOrWhiteSpace(director))
            {
                continue;
            }

            people.Add(new PersonInfo
            {
                Name = director,
                Type = PersonKind.Director
            });
        }

        return new MetadataResult<Movie>
        {
            HasMetadata = true,
            Item = item,
            People = people
        };
    }

    public Task<HttpResponseMessage> GetImageResponse(
        string url,
        CancellationToken cancellationToken)
    {
        return _httpClientFactory
            .CreateClient()
            .GetAsync(url, cancellationToken);
    }
}
